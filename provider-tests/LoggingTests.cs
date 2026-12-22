using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ReVerse.Capture.Capturing;
using ReVerse.Traffic;

namespace Provider.Tests;

internal static partial class LoggingTests
{
    internal static void Run()
    {
        var folder = Path.Combine(Path.GetTempPath(), "reverse-logging-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var payload = new string('x', 20_000) + "\n\"quoted\"";
            using (var requests = new RequestLog(folder))
            using (var detailed = new DetailedTrafficLog(folder))
            {
                detailed.Write("disabled", new JsonObject());
                Assert.That(!Directory.GetFiles(folder, "detailed-traffic-*.jsonl").Any(), "disabled logging creates no file");
                detailed.Enabled = true;
                for (var i = 0; i < 140; i++)
                {
                    requests.WriteAsync(new JsonObject { ["type"] = "request", ["index"] = i, ["payload"] = payload }).GetAwaiter().GetResult();
                    detailed.Write("traffic", new JsonObject { ["index"] = i, ["payload"] = payload });
                }
                Parallel.For(140, 340, i => requests.WriteAsync(new JsonObject { ["type"] = "request", ["index"] = i, ["payload"] = payload }).GetAwaiter().GetResult());
                Assert.That(requests.LastError is null && detailed.LastError is null, "healthy writes report no error");
            }
            CheckFiles(folder, "requests", 340, false);
            CheckFiles(folder, "detailed-traffic", 140, true);
            using (var append = new RequestLog(folder))
                append.WriteAsync(new JsonObject { ["type"] = "request", ["index"] = 340, ["payload"] = payload }).GetAwaiter().GetResult();
            CheckFiles(folder, "requests", 341, false);

            var blocked = Path.Combine(folder, "blocked");
            File.WriteAllText(blocked, "not a directory");
            using var failedRequests = new RequestLog(blocked);
            using var failedDetailed = new DetailedTrafficLog(blocked) { Enabled = true };
            var requestFailures = 0;
            var detailedFailures = 0;
            failedRequests.Failed += _ => requestFailures++;
            failedDetailed.Failed += _ => detailedFailures++;
            for (var i = 0; i < 2; i++)
            {
                failedRequests.WriteAsync(new JsonObject { ["index"] = i }).GetAwaiter().GetResult();
                failedDetailed.Write("failure", new JsonObject { ["index"] = i });
            }
            failedDetailed.FlushAsync().GetAwaiter().GetResult();
            Assert.That(failedRequests.LastError is not null && failedDetailed.LastError is not null, "file failures remain observable");
            Assert.That(requestFailures == 1 && detailedFailures == 1, "repeated failures notify once");
            Overload(Path.Combine(folder, "overload"));
            Budget(Path.Combine(folder, "budget"));
            Gap(Path.Combine(folder, "gap"));
            Toggle(Path.Combine(folder, "toggle"));
            StaleCheck(Path.Combine(folder, "stale"));
            Latencies();
        }
        finally { Directory.Delete(folder, recursive: true); }
        Console.WriteLine("PASS Serilog JSON compatibility, rolling, concurrent writes, reopen, disabled logging and file failure reporting");
    }

    private static JsonElement[] Read(string folder) => !Directory.Exists(folder) ? [] : Directory.GetFiles(folder, "detailed-traffic-*.jsonl")
        .SelectMany(File.ReadLines).Select(line => JsonDocument.Parse(line).RootElement).ToArray();

    private static void Overload(string folder)
    {
        const int attempts = DetailedTrafficLog.QueueCapacity * 2;
        using var release = new ManualResetEventSlim();
        using (var detailed = new DetailedTrafficLog(folder) { Enabled = true })
        {
            detailed.Write("blocked", Hold(release));
            for (var i = 0; i < attempts; i++) detailed.Write("burst", new JsonObject { ["index"] = i });
            release.Set();
        }
        var records = Read(folder);
        var written = records.Count(r => r.GetProperty("type").GetString() == "burst");
        var dropped = records.Where(r => r.GetProperty("type").GetString() == "loggingGap")
            .Sum(r => r.GetProperty("data").GetProperty("droppedSinceLastReport").GetInt64());
        Assert.That(written > 0 && dropped > 0 && written + dropped == attempts, "every overload record is written or counted as dropped");
    }

    private sealed class Blocked(ManualResetEventSlim release)
    {
        public bool Released { get { release.Wait(TimeSpan.FromSeconds(10)); return true; } }
    }

    [JsonSerializable(typeof(Blocked))]
    private sealed partial class BlockedJsonContext : JsonSerializerContext;

    private static JsonObject Hold(ManualResetEventSlim release) =>
        new() { ["blocked"] = JsonValue.Create(new Blocked(release), BlockedJsonContext.Default.Blocked) };

    private static void Toggle(string folder)
    {
        var on = false;
        var checks = 0;
        using (var detailed = new DetailedTrafficLog(folder, () => { checks++; return on; }))
        {
            for (var i = 0; i < 1000; i++) detailed.Write("off", new JsonObject());
            Assert.That(checks < 50, "disabled logging does not check the control file for every record");
            on = true;
            Assert.That(detailed.IsEnabled, "an explicit check sees the change at once");
            detailed.Write("on", new JsonObject());
            on = false;
            Assert.That(!detailed.IsEnabled, "an explicit check sees logging stop at once");
            detailed.Write("off", new JsonObject());
        }
        Assert.That(Read(folder).Select(r => r.GetProperty("type").GetString()).SequenceEqual(["on"]), "only records made while logging is on are written");
    }

    private static void Budget(string folder)
    {
        using var release = new ManualResetEventSlim();
        using var detailed = new DetailedTrafficLog(folder) { Enabled = true };
        detailed.Write("blocked", Hold(release));
        for (var i = 0; i < 64; i++)
        {
            var headers = new Dictionary<string, string?[]> { ["value"] = [new string('h', 512 * 1024)] };
            detailed.Write("headers", new JsonObject { ["headers"] = headers.ToJson() }, DetailedTrafficLog.SizeOf(headers));
        }
        var status = JsonDocument.Parse(detailed.TakeStatus().ToJsonString()).RootElement;
        release.Set();
        Assert.That(status.GetProperty("droppedRecords").GetInt64() > 0
            && status.GetProperty("pendingBytes").GetInt64() is > DetailedTrafficLog.MaxQueuedBytes / 2 and <= DetailedTrafficLog.MaxQueuedBytes,
            "large headers count toward the memory limit");
    }

    private static void Gap(string folder)
    {
        using var detailed = new DetailedTrafficLog(folder) { Enabled = true };
        detailed.Write("oversized", new JsonObject(), (int)DetailedTrafficLog.MaxQueuedBytes);
        detailed.FlushAsync().GetAwaiter().GetResult();
        Assert.That(Directory.GetFiles(folder, "detailed-traffic-*.jsonl").SelectMany(path =>
        {
            using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
            return reader.ReadToEnd().Split('\n');
        }).Any(line => line.Contains("loggingGap")), "flushing writes an outstanding gap");
    }

    private static void StaleCheck(string folder)
    {
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var calls = 0;
        using var detailed = new DetailedTrafficLog(folder, () =>
        {
            if (Interlocked.Increment(ref calls) != 1) return false;
            entered.Set();
            release.Wait(TimeSpan.FromSeconds(10));
            return true;
        });
        var older = Task.Run(() => detailed.IsEnabled);
        Assert.That(entered.Wait(TimeSpan.FromSeconds(10)), "first check started");
        var newer = Task.Run(() => detailed.IsEnabled);
        newer.Wait(200);
        release.Set();
        Task.WaitAll(older, newer);
        Assert.That(older.Result && !newer.Result && !detailed.IsActive, "an older check cannot replace a newer result");
    }

    private static void Latencies()
    {
        var window = new LatencyWindow(capacity: 100);
        Assert.That(window.Take() is null, "an empty window has no summary");
        for (var i = 1; i <= 100; i++) window.Add(i);
        Assert.That(window.Take() is { Count: 100, AverageMs: 50.5, P50Ms: 50, P95Ms: 95, P99Ms: 99, MaxMs: 100 }, "percentiles");
        for (var i = 0; i < 1000; i++) window.Add(i == 500 ? 9999 : 1);
        Assert.That(window.Take() is { Count: 1000, MaxMs: 9999 }, "an oversized window keeps its count and maximum");
        Assert.That(window.Take() is null, "taking a summary starts a new window");
    }

    private static void CheckFiles(string folder, string prefix, int count, bool detailed)
    {
        var files = Directory.GetFiles(folder, prefix + "-*.jsonl");
        Assert.That(files.Length > 1, "logging rolls at 1 MB");
        var indexes = new HashSet<int>();
        foreach (var file in files)
        {
            Assert.That(new FileInfo(file).Length < JsonFileLog.FileSizeLimitBytes + 21_000, "size limit permits at most the final event");
            foreach (var line in File.ReadLines(file))
            {
                using var document = JsonDocument.Parse(line);
                var record = document.RootElement;
                Assert.That(record.GetProperty("type").GetString() == (detailed ? "traffic" : "request"), "JSON envelope preserved");
                var data = detailed ? record.GetProperty("data") : record;
                Assert.That(indexes.Add(data.GetProperty("index").GetInt32()), "no duplicate record");
                Assert.That(data.GetProperty("payload").GetString()!.EndsWith("\n\"quoted\""), "JSON escaping preserved");
            }
        }
        Assert.That(indexes.Count == count && indexes.SetEquals(Enumerable.Range(0, count)), "all records survive rolling and disposal");
    }
}
