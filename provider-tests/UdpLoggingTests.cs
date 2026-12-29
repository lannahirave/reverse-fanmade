using System.Collections.Concurrent;
using System.Text;
using System.Text.Json.Nodes;
using ReVerse.Capture.Logging;
using ReVerse.Capture.Signaling;

namespace Provider.Tests;

internal static class UdpLoggingTests
{
    internal static void Run()
    {
        var folder = Path.Combine(Path.GetTempPath(), "reverse-udp-log-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using (var disabled = new UdpTrafficLog(Path.Combine(folder, "disabled"), new()))
                disabled.Record("ignored", bytes: new byte[12]);
            Assert.That(!Directory.Exists(Path.Combine(folder, "disabled")), "disabled UDP logging creates no files");
            var bytes = Encoding.UTF8.GetBytes(new string('x', 300_000));
            using (var log = new UdpTrafficLog(folder, new() { Enabled = true, MaxQueuedBytes = 64 * 1024 * 1024 }))
            {
                for (var i = 0; i < 40; i++) log.Record("rotation_test", sender: "alice", recipient: "bob", details: new JsonObject { ["index"] = i }, bytes: bytes);
                Assert.That(log.DroppedRecords == 0, "rotation records unexpectedly dropped");
            }
            var files = Directory.GetFiles(folder, "udp-*.jsonl");
            Assert.That(files.Length >= 2, "UDP files roll at 10 MB");
            Assert.That(Directory.GetFiles(folder, "udp-*").Length == files.Length, "UDP events are written to one format only");
            Assert.That(files.All(f => new FileInfo(f).Length < UdpTrafficLog.FileSizeLimitBytes + 1_500_000), "roll threshold exceeded by more than one record");
            Assert.That(files.Any(f => new FileInfo(f).Length >= UdpTrafficLog.FileSizeLimitBytes), "UDP did not use 10 MB limit");
            var records = Read(folder);
            Assert.That(records.Length == 40, "shutdown did not drain all records");
            foreach (var record in records)
            {
                Assert.Bytes(bytes, Hex(record), "raw payload changed");
                Assert.That(record["payload"]!["base64"] is null, "payload bytes are stored once");
            }
            var credential = Encoding.ASCII.GetBytes("do-not-write-registration-secret");
            var fragment = new WirePacket(0x80, "abcd", "1234", 1,
                [new WireFragment(0x0d, 0x1c, 0, credential)]).Encode();
            var masked = UdpPayload.Describe(fragment, "wire_in");
            Assert.That(masked.Hex is null && masked.Decoded is not null, "credential fragment was logged");
            Assert.That(UdpPayload.Describe(credential, "registration").Hex is null, "registration was not masked");
            var blocked = Path.Combine(folder, "blocked");
            File.WriteAllText(blocked, "not a directory");
            using (var failed = new UdpTrafficLog(blocked, new() { Enabled = true })) failed.Record("disk_failure", bytes: new byte[] { 1, 2 });
            QueueBounds();
            DropReports();
            Retention(Path.Combine(folder, "retention"));
            Routing(Path.Combine(folder, "routing"));
        }
        finally { Directory.Delete(folder, recursive: true); }
        Console.WriteLine("PASS UDP files, 10 MB rotation, 5 GB limit, payload fidelity, masking, shutdown drain, queue gaps and disk failure");
    }

    private static void QueueBounds()
    {
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var written = new ConcurrentQueue<UdpLogRecord>();
        using var log = new UdpTrafficLog(new UdpLogOptions { Enabled = true, QueueCapacity = 1 }, record =>
        {
            entered.Set();
            if (!release.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException();
            written.Enqueue(record);
        });
        try
        {
            log.Record("first");
            Assert.That(entered.Wait(TimeSpan.FromSeconds(5)), "log writer did not start");
            log.Record("second");
            log.Record("overflow");
            Assert.That(log.DroppedRecords == 1, "full log queue was not counted");
        }
        finally { release.Set(); }
        log.Dispose();
        Assert.That(written.Any(r => r.Stage == "logging_gap") && written.Any(r => r.Stage == "second"), "drop report or final queued record missing");
        using var byteLimit = new UdpTrafficLog(new UdpLogOptions { Enabled = true, MaxQueuedBytes = 4096 }, written.Enqueue);
        byteLimit.Record("too_large", bytes: new byte[1]);
        byteLimit.Dispose();
        Assert.That(byteLimit.DroppedRecords == 1, "copied-byte budget was not enforced");
        var attempts = 0;
        using var faultedWriter = new UdpTrafficLog(new UdpLogOptions { Enabled = true }, record =>
        {
            if (Interlocked.Increment(ref attempts) == 1) throw new IOException("injected sink failure");
            written.Enqueue(record);
        });
        faultedWriter.Record("fails");
        faultedWriter.Record("survives");
        faultedWriter.Dispose();
        Assert.That(written.Any(r => r.Stage == "survives"), "writer failure prevented later events or shutdown");
    }

    private static void DropReports()
    {
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var written = new ConcurrentQueue<UdpLogRecord>();
        var writes = 0;
        using var log = new UdpTrafficLog(new UdpLogOptions { Enabled = true, QueueCapacity = 4 }, record =>
        {
            if (Interlocked.Increment(ref writes) == 1)
            {
                entered.Set();
                if (!release.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException();
            }
            Thread.Sleep(5);
            written.Enqueue(record);
        });
        Assert.That(log.HasRoom(0) && !log.HasRoomForStep(0) && log.DroppedRecords == 0, "a step that is not logged was counted as dropped");
        Assert.That(!log.HasRoom(64 * 1024 * 1024) && log.DroppedRecords == 1, "a payload over the byte limit was not counted once");
        log.Record("first");
        Assert.That(entered.Wait(TimeSpan.FromSeconds(5)), "log writer did not start");
        for (var i = 0; i < 4; i++) log.Record("waiting");
        Assert.That(!log.HasRoom(0) && log.DroppedRecords == 2, "a full queue was not reported before building the record");
        release.Set();
        var timer = System.Diagnostics.Stopwatch.StartNew();
        while (timer.ElapsedMilliseconds < 1500)
            for (var i = 0; i < 20; i++) log.Record("flood");
        log.Dispose();
        var elapsed = timer.Elapsed.TotalSeconds;
        var reports = written.Where(r => r.Stage == "logging_gap").ToArray();
        Assert.That(reports.Length >= 2 && reports.Length <= (int)elapsed + 2, $"{reports.Length} drop reports in {elapsed:F1} s");
        Assert.That(reports[^1].Details!["droppedTotal"]!.GetValue<long>() == log.DroppedRecords
            && reports.Sum(r => r.Details!["droppedSinceLastReport"]!.GetValue<long>()) == log.DroppedRecords, "drop reports do not add up to the total");
    }

    private static void Retention(string folder)
    {
        Assert.That(UdpTrafficLog.RetainedFileCount * UdpTrafficLog.FileSizeLimitBytes == 5_000_000_000, "UDP files are limited to 5 GB");
        Directory.CreateDirectory(folder);
        for (var i = 1; i <= UdpTrafficLog.RetainedFileCount + 5; i++) File.WriteAllText(Path.Combine(folder, $"udp-20200101_{i:d3}.jsonl"), "{}");
        foreach (var other in new[] { "backend-20200101.jsonl", "detailed-traffic-20200101.jsonl" }) File.WriteAllText(Path.Combine(folder, other), "{}");
        using (var log = new UdpTrafficLog(folder, new() { Enabled = true })) log.Record("newest");
        var kept = Directory.GetFiles(folder, "udp-*.jsonl").Select(Path.GetFileName).ToHashSet();
        Assert.That(kept.Count == UdpTrafficLog.RetainedFileCount, $"{kept.Count} UDP files kept");
        Assert.That(!kept.Contains("udp-20200101_006.jsonl") && kept.Contains("udp-20200101_007.jsonl") && kept.Contains("udp-20200101_505.jsonl"), "the oldest UDP files were not the ones deleted");
        Assert.That(File.Exists(Path.Combine(folder, "backend-20200101.jsonl")) && File.Exists(Path.Combine(folder, "detailed-traffic-20200101.jsonl")), "other logs were deleted");
    }

    private static byte[] Hex(JsonNode record) => Convert.FromHexString(record["payload"]!["hex"]!.GetValue<string>());

    private static void Routing(string folder)
    {
        using var log = new UdpTrafficLog(folder, new() { Enabled = true });
        using var room = new Room(members: [new("alice", 1), new("bob", 2), new("carol", 2)], udp: log);
        room.Ready();
        var body = Bytes.Route([2, 3], Bytes.Block(1, 2));
        room.Conversations["alice"].Application(4, 1, 0x10, body, "multicast");
        Assert.That(room.Take("bob")?.ForwardingId == "multicast" && room.Take("carol")?.ForwardingId == "multicast", "recipient queues lost correlation");
        Assert.Throws<WireFormatException>(() => room.Conversations["alice"].Application(4, 1, 0x10,
            Bytes.Route([2, 99], Bytes.Block(1, 2)), "rejected"), "foreign route accepted");
        room.Empty();
        for (var i = 0; i < 128; i++)
            Assert.That(room.Directory.Queue(Room.Session, "bob", new SignalingDelivery(4, 1, 0x10, [])), "queue fill failed");
        room.Conversations["alice"].Application(4, 1, 0x10, Bytes.Route([2, 3], Bytes.Block(1, 2)), "overflow");
        Assert.That(room.PayloadAudits[^1].Outcome == "recipient_queue_full_dropped"
            && room.Directory.DeliveryStatus(Room.Session, "bob", Room.Connection("bob")) == (128, 1)
            && room.Take("carol")?.ForwardingId == "overflow" && room.Directory.IsActive(Room.Session),
            "a full peer queue drops only that player's copy and keeps the session");
        log.Dispose();
        var records = Read(folder);
        Assert.That(records.Count(r => r["stage"]!.GetValue<string>() == "forward_queued" && r["forwardingId"]!.GetValue<string>() == "multicast") == 2, "multicast recipients not logged individually");
        Assert.That(records.Any(r => r["stage"]!.GetValue<string>() == "forward_rejected" && r["forwardingId"]!.GetValue<string>() == "rejected"), "rejection reason missing");
        Assert.That(records.Any(r => r["stage"]!.GetValue<string>() == "forward_dropped" && r["forwardingId"]!.GetValue<string>() == "overflow"), "peer queue drop missing");
    }

    internal static JsonNode[] Read(string folder) => Directory.GetFiles(folder, "udp-*.jsonl")
        .SelectMany(File.ReadAllLines).Select(line => JsonNode.Parse(line)!).ToArray();

    internal static void CheckNetwork(string folder, IReadOnlyList<Credential> credentials, UdpLogDetail detail)
    {
        var records = Read(folder);
        var all = string.Join("\n", records.Select(r => r.ToJsonString()));
        foreach (var credential in credentials)
            foreach (var secret in new[] { credential.Identity, credential.Secret, credential.Psk, Convert.ToHexString(credential.SecretBytes), Convert.ToBase64String(credential.SecretBytes) })
                Assert.That(!all.Contains(secret, StringComparison.Ordinal), "UDP log exposed credentials");
        if (detail == UdpLogDetail.Messages) { CheckMessages(records); return; }
        foreach (var stage in new[] { "datagram_received", "datagram_sent", "association_authenticated", "plaintext_received", "packet_parsed",
            "application_received", "delivery_dequeued", "packet_sent", "packet_acknowledged", "packet_retransmitted", "datagram_size_rejected", "association_closed" })
            Assert.That(records.Any(r => r["stage"]!.GetValue<string>() == stage), "missing UDP stage " + stage);
        Assert.That(records.Any(r => r["stage"]!.GetValue<string>() == "packet_parsed" && r["details"]?["isDuplicate"]?.GetValue<bool>() == true), "wire retry not recorded");
        Assert.That(records.Any(r => r["stage"]!.GetValue<string>() == "datagram_received" && r["payload"]?["byteCount"]?.GetValue<int>() == 4096
            && r["payload"]?["hex"]?.GetValue<string>() is { Length: > 0 }), "oversized rejected datagram was not captured in full");
        var forwards = records.Where(r => r["stage"]!.GetValue<string>() == "forward_queued").ToArray();
        Assert.That(forwards.Length == 3, "forwarding logs duplicated or missing");
        foreach (var forward in forwards)
        {
            var id = forward["forwardingId"]!.GetValue<string>();
            var related = records.Where(r => r["forwardingId"]?.GetValue<string>() == id).ToArray();
            foreach (var stage in new[] { "application_received", "delivery_dequeued", "packet_sent", "datagram_sent" })
                Assert.That(related.Any(r => r["stage"]!.GetValue<string>() == stage), "forwarding correlation missing at " + stage);
            var delivery = related.Single(r => r["stage"]!.GetValue<string>() == "delivery_dequeued");
            var reader = new WireReader(Hex(delivery));
            _ = reader.ReadBytes16(); _ = reader.ReadUInt16();
            Assert.Bytes(Hex(forward), reader.ReadBytes16().Span, "forwarded payload differs from received peer payload");
            Assert.That(forward["sender"]!.GetValue<string>() != forward["recipient"]!.GetValue<string>(), "missing sender/recipient identities");
        }
        Console.WriteLine("PASS real UDP sender/recipient attribution, raw bytes, forwarding correlation, duplicate/ACK events and credential masking");
    }

    private static void CheckMessages(JsonNode[] records)
    {
        var stages = records.Select(r => r["stage"]!.GetValue<string>()).ToArray();
        foreach (var stage in new[] { "association_authenticated", "application_registered", "forward_queued", "packet_retransmitted", "datagram_size_rejected", "handshake_rejected", "association_closed" })
            Assert.That(stages.Contains(stage), "missing UDP stage " + stage);
        foreach (var stage in new[] { "datagram_received", "datagram_sent", "plaintext_received", "packet_parsed", "application_received",
            "peer_payload_forwarded", "delivery_dequeued", "packet_sent", "packet_acknowledged", "logging_gap" })
            Assert.That(!stages.Contains(stage), "unexpected UDP stage " + stage);
        var forwards = records.Where(r => r["stage"]!.GetValue<string>() == "forward_queued").ToArray();
        Assert.That(forwards.Length == 3, "each forwarded message is logged once");
        foreach (var forward in forwards)
            Assert.That(Hex(forward) is [2, 1, ..] && forward["sender"]!.GetValue<string>() != forward["recipient"]!.GetValue<string>()
                && forward["details"]!["senderNonce"] is not null && forward["details"]!["destinationNonce"] is not null, "forwarded message is incomplete");
        Console.WriteLine("PASS default UDP detail: one complete entry per forwarded message, problems and connections, no credentials");
    }
}
