using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Channels;

namespace ReVerse.Traffic;

public sealed class DetailedTrafficLog : IDisposable
{
    public const int QueueCapacity = 16384;
    public const long MaxQueuedBytes = 32 * 1024 * 1024;
    private const long RecordCost = 1024;
    private const long EnabledCheckMilliseconds = 250;
    private readonly JsonFileLog log;
    private readonly Func<bool>? enabledProvider;
    private readonly Channel<Entry> queue = Channel.CreateBounded<Entry>(new BoundedChannelOptions(QueueCapacity) { SingleReader = true });
    private readonly LatencyWindow writes = new();
    private readonly Task writer;
    private readonly Lock refreshing = new();
    private bool enabled;
    private bool provided;
    private long nextCheck;
    private long queuedBytes;
    private long dropped;
    private long reportedDrops;
    private int disposed;

    private readonly record struct Entry(DateTimeOffset TimestampUtc, string Type, JsonObject? Data, long Cost, TaskCompletionSource? Flushed = null);

    public DetailedTrafficLog(string directoryPath, Func<bool>? enabledProvider = null)
    {
        log = new JsonFileLog(directoryPath, "detailed-traffic");
        this.enabledProvider = enabledProvider;
        writer = Task.Run(DrainAsync);
    }

    public string DirectoryPath => log.DirectoryPath;
    public bool Enabled { get => Volatile.Read(ref enabled); set => Volatile.Write(ref enabled, value); }
    public Exception? LastError => log.LastError;
    public event Action<Exception>? Failed { add => log.Failed += value; remove => log.Failed -= value; }

    public bool IsEnabled => Enabled || enabledProvider is not null && Refresh(force: true);

    public bool IsActive => Enabled || enabledProvider is not null
        && (Environment.TickCount64 >= Volatile.Read(ref nextCheck) ? Refresh(force: false) : Volatile.Read(ref provided));

    private bool Refresh(bool force)
    {
        lock (refreshing)
        {
            if (!force && Environment.TickCount64 < nextCheck) return provided;
            var value = enabledProvider!();
            Volatile.Write(ref provided, value);
            Volatile.Write(ref nextCheck, Environment.TickCount64 + EnabledCheckMilliseconds);
            return value;
        }
    }

    public static int SizeOf(string? text) => text is null ? 0 : text.Length * sizeof(char);

    public static int SizeOf<T>(Dictionary<string, T> headers) where T : IEnumerable<string?> =>
        headers.Sum(header => 128 + SizeOf(header.Key) + header.Value.Sum(value => 32 + SizeOf(value)));

    public void Write(string type, JsonObject data, int variableBytes = 0)
    {
        if (!IsActive) return;
        var cost = RecordCost + variableBytes;
        if (Interlocked.Add(ref queuedBytes, cost) <= MaxQueuedBytes
            && queue.Writer.TryWrite(new(DateTimeOffset.UtcNow, type, data, cost))) return;
        Interlocked.Add(ref queuedBytes, -cost);
        Interlocked.Increment(ref dropped);
    }

    public async Task FlushAsync()
    {
        var flushed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try { await queue.Writer.WriteAsync(new(default, "", null, 0, flushed)); }
        catch (ChannelClosedException) { await writer; return; }
        await flushed.Task;
    }

    public JsonObject TakeStatus() => new JsonObject
    {
        ["pendingRecords"] = queue.Reader.Count, ["pendingBytes"] = Interlocked.Read(ref queuedBytes),
        ["droppedRecords"] = Interlocked.Read(ref dropped), ["write"] = writes.Take().ToJson()
    };

    private async Task DrainAsync()
    {
        await foreach (var entry in queue.Reader.ReadAllAsync())
        {
            try
            {
                ReportDrops();
                if (entry.Flushed is not null) continue;
                var started = Stopwatch.GetTimestamp();
                log.Write(new JsonObject { ["timestampUtc"] = entry.TimestampUtc, ["type"] = entry.Type, ["data"] = entry.Data }.ToJsonString());
                writes.AddSince(started);
            }
            catch (Exception exception) { ReportFailure(exception); }
            finally
            {
                Interlocked.Add(ref queuedBytes, -entry.Cost);
                entry.Flushed?.TrySetResult();
            }
        }
        try { ReportDrops(); }
        catch (Exception exception) { ReportFailure(exception); }
    }

    private void ReportFailure(Exception exception)
    {
        try { log.ReportFailure(exception); }
        catch (Exception) { }
    }

    private void ReportDrops()
    {
        var total = Interlocked.Read(ref dropped);
        if (total == reportedDrops) return;
        var sinceLastReport = total - reportedDrops;
        reportedDrops = total;
        log.Write(new JsonObject
        {
            ["timestampUtc"] = DateTimeOffset.UtcNow, ["type"] = "loggingGap",
            ["data"] = new JsonObject { ["droppedSinceLastReport"] = sinceLastReport, ["droppedTotal"] = total }
        }.ToJsonString());
    }

    public static JsonNode? Payload(ReadOnlySpan<byte> bytes) => new TrafficPayload(bytes.ToArray()).ToJson();

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        queue.Writer.TryComplete();
        writer.GetAwaiter().GetResult();
        log.Dispose();
    }
}

public sealed class TrafficPayload(byte[] bytes)
{
    public int ByteCount => bytes.Length;
    public string Base64 => Convert.ToBase64String(bytes);
    public string? Utf8 => System.Text.Unicode.Utf8.IsValid(bytes) ? Encoding.UTF8.GetString(bytes) : null;
}

public delegate void TrafficTap(ReadOnlySpan<byte> bytes);

public sealed class TrafficTapStream(Stream inner, TrafficTap? onRead = null, TrafficTap? onWrite = null) : Stream
{
    public override bool CanRead => inner.CanRead;
    public override bool CanSeek => inner.CanSeek;
    public override bool CanWrite => inner.CanWrite;
    public override long Length => inner.Length;
    public override long Position { get => inner.Position; set => inner.Position = value; }

    public override int Read(byte[] buffer, int offset, int count)
    {
        var read = inner.Read(buffer, offset, count);
        if (read > 0) onRead?.Invoke(buffer.AsSpan(offset, read));
        return read;
    }

    public override int Read(Span<byte> buffer)
    {
        var read = inner.Read(buffer);
        if (read > 0) onRead?.Invoke(buffer[..read]);
        return read;
    }

    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        var read = await inner.ReadAsync(buffer.AsMemory(offset, count), cancellationToken);
        if (read > 0) onRead?.Invoke(buffer.AsSpan(offset, read));
        return read;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var read = await inner.ReadAsync(buffer, cancellationToken);
        if (read > 0) onRead?.Invoke(buffer.Span[..read]);
        return read;
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        inner.Write(buffer, offset, count);
        if (count > 0) onWrite?.Invoke(buffer.AsSpan(offset, count));
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        inner.Write(buffer);
        if (!buffer.IsEmpty) onWrite?.Invoke(buffer);
    }

    public override async Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        await inner.WriteAsync(buffer.AsMemory(offset, count), cancellationToken);
        if (count > 0) onWrite?.Invoke(buffer.AsSpan(offset, count));
    }

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        await inner.WriteAsync(buffer, cancellationToken);
        if (!buffer.IsEmpty) onWrite?.Invoke(buffer.Span);
    }

    public override void Flush() => inner.Flush();
    public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);
    public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
    public override void SetLength(long value) => inner.SetLength(value);
}
