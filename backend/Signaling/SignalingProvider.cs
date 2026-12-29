using System.Collections.Concurrent;
using ReVerse.Capture.Logging;
using Serilog;
using System.Diagnostics;
using System.Net;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Org.BouncyCastle.Tls;
using ReVerse.Capture.Capturing;
using ReVerse.Capture.Serialization;
using ReVerse.Traffic;

namespace ReVerse.Capture.Signaling;


public sealed class SignalingProvider(SignalingOptions options, SignalingDirectory directory,
    RequestLog log, DetailedTrafficLog detailed, ILogger<SignalingProvider> logger, UdpTrafficLog? udp = null) : BackgroundService
{
    private readonly ConcurrentDictionary<string, (string Connection, string Session, string Account)> endpoints = new();
    private readonly ConcurrentDictionary<string, (string? Id, ulong Sequence, int Attempt)> activeSends = new();
    private DtlsUdpHost? host;
    private long hostEvents;
    private long droppedAuditRecords;
    private readonly Channel<JsonObject> audits = Channel.CreateBounded<JsonObject>(256);

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!options.Enabled) { Log.ForContext("UserFacing", true).Information("Player connection support is disabled in settings."); return; }
        host = new DtlsUdpHost(IPAddress.Parse(options.BindAddress), options.Port, options.MaxConnections,
            options.HandshakeTimeoutSeconds, directory.LookupPsk,
            (_, _, _) => { }, HostStage, queueCapacity: 128,
            datagramLog: (direction, remote, bytes) =>
            {
                var step = udp?.HasRoomForStep(bytes.Length) == true;
                if (!step && !detailed.IsActive) return;
                var captured = bytes.ToArray();
                endpoints.TryGetValue(remote.ToString(), out var owner);
                var sending = direction == "backendToClient" && activeSends.TryGetValue(remote.ToString(), out var send) ? send : default;
                if (step) udp!.Record(direction == "clientToBackend" ? "datagram_received" : "datagram_sent",
                    owner.Connection, owner.Session,
                    direction == "clientToBackend" ? owner.Account ?? remote.ToString() : "backend",
                    direction == "clientToBackend" ? "backend" : owner.Account ?? remote.ToString(), sending.Id,
                    details: new JsonObject { ["direction"] = direction, ["wireSequence"] = sending.Sequence == 0 ? (ulong?)null : sending.Sequence,
                        ["attempt"] = sending.Attempt == 0 ? (int?)null : sending.Attempt, ["remoteAddress"] = remote.Address.ToString(), ["remotePort"] = remote.Port,
                        ["localAddress"] = options.BindAddress, ["localPort"] = options.Port }, bytes: captured, payloadKind: "datagram");
                detailed.Write("udpDatagram", new JsonObject
                {
                    ["direction"] = direction, ["remoteAddress"] = remote.Address.ToString(), ["remotePort"] = remote.Port,
                    ["localPort"] = options.Port, ["payload"] = DetailedTrafficLog.Payload(captured)
                }, captured.Length);
            }, connectedEndpoint: (identity, transport, token, info) =>
            {
                try { Connected(identity, transport, token, info); }
                finally { endpoints.TryRemove(info.RemoteEndPoint.ToString(), out _); }
            },
            peerEvent: (remote, stage) =>
            {
                udp?.Record(stage, sender: remote.ToString(), recipient: "backend",
                    details: new JsonObject { ["remoteAddress"] = remote.Address.ToString(), ["remotePort"] = remote.Port, ["localPort"] = options.Port });
                if (detailed.IsActive)
                    detailed.Write("signalingTransport", new JsonObject { ["stage"] = stage, ["remoteAddress"] = remote.Address.ToString(), ["remotePort"] = remote.Port });
            });
        await host.StartAsync(cancellationToken);
        directory.SetListening(true);
        Log.ForContext("UserFacing", true).Information("Player connection support is listening on UDP port {Port}.", options.Port);
        logger.LogDebug("Signaling UDP bound at {Bind}:{Port}; advertised {PublicHost}:{PublicPort}; extended replies {Experimental}.",
            options.BindAddress, options.Port, options.PublicHost, options.PublicPort, options.ExperimentalReplies);
        if (options.ExperimentalReplies)
            logger.LogDebug("Signaling reply settings: type19={Reply19}, type21={Reply21}, registration fieldB={FieldB}.",
                options.Reply19, options.Reply21, options.RegistrationFieldBIsPeerNumber ? "peer-number" : options.RegistrationFieldB.ToString());
        if (options.NegativeControlReply is { } negativeReply)
            Log.ForContext("UserFacing", true).Warning("Connection test mode {Reply} is enabled. Players cannot complete connection setup in this mode.", negativeReply);
        if (options.PeerDiagnostics)
            logger.LogDebug("Peer diagnostics enabled; payload contents and identity values are excluded.");
        await base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (host is null) return;
        var writer = WriteAudit();
        try { await await Task.WhenAny(host.Completion, writer).WaitAsync(stoppingToken); }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        finally
        {
            directory.SetListening(false);
            try { await host.StopAsync(); }
            finally { audits.Writer.TryComplete(); }
            await writer;
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        directory.SetListening(false);
        if (host is not null) await host.StopAsync(cancellationToken);
        await base.StopAsync(cancellationToken);
    }

    public override void Dispose()
    {
        directory.SetListening(false);
        if (host is not null) host.DisposeAsync().AsTask().GetAwaiter().GetResult();
        base.Dispose();
    }

    private void HostStage(string stage)
    {
        var number = Interlocked.Increment(ref hostEvents);

        if (number <= 64 || number % 100 == 0)
            Audit("transport", null, null, null, new JsonObject { ["stage"] = stage, ["eventCount"] = number });
    }

    private void Connected(byte[] identity, DtlsTransport transport, CancellationToken stopping, DtlsPeerInfo info)
    {
        var remote = info.RemoteEndPoint;
        var authenticated = Stopwatch.GetTimestamp();
        string connection = Guid.NewGuid().ToString("N")[..12];
        var peer = directory.Attach(identity, connection, info.Signal);
        if (peer is null)
        {
            Audit("association_rejected", connection, null, null, new JsonObject { ["reason"] = "expired_or_duplicate_identity" });
            udp?.Record("association_rejected", connection, sender: remote?.ToString(), recipient: "backend",
                details: new JsonObject { ["reason"] = "expired_or_duplicate_identity" });
            detailed.Write("signalingClosed", new JsonObject { ["connection"] = connection, ["remoteAddress"] = remote?.Address.ToString(), ["remotePort"] = remote?.Port,
                ["reason"] = "expired_or_duplicate_identity" });
            return;
        }
        if (remote is not null) endpoints[remote.ToString()] = (connection, peer.Session, peer.Account);
        udp?.Record("association_authenticated", connection, peer.Session, peer.Account, "backend",
            details: new JsonObject { ["remoteAddress"] = remote?.Address.ToString(), ["remotePort"] = remote?.Port,
                ["peerNumber"] = peer.Number, ["nonce"] = peer.Nonce, ["representative"] = peer.Representative,
                ["members"] = peer.Peers.Select(p => new JsonObject { ["account"] = p.Account, ["number"] = p.Number, ["nonce"] = p.Nonce }).ToJsonArray() });
        var timing = new SignalingTiming();
        var milestones = new HashSet<string>(StringComparer.Ordinal);
        void Milestone(string stage)
        {
            if (milestones.Add(stage)) detailed.Write("signalingMilestone", new JsonObject { ["stage"] = stage, ["connection"] = connection, ["session"] = peer.Session, ["account"] = peer.Account,
                ["sinceAuthenticatedMs"] = LatencyWindow.ElapsedMs(authenticated) });
        }
        detailed.Write("signalingConnected", new JsonObject { ["connection"] = connection, ["session"] = peer.Session, ["account"] = peer.Account, ["number"] = peer.Number,
            ["players"] = peer.Peers.Count, ["remoteAddress"] = remote?.Address.ToString(), ["remotePort"] = remote?.Port,
            ["handshakeMs"] = Math.Round(info.HandshakeDuration.TotalMilliseconds, 3) });
        var closeReason = "session_unavailable";
        var deliveries = new Dictionary<ulong, SignalingDelivery>();
        long received = 0, sent = 0, forwarded = 0;
        long payloadRecords = 0, secondaryPayloads = 0;
        var peerSampling = new PeerDiagnosticSampling();
        var wire = new WireConnection(limits: new WireLimits { MaxPacketBytes = 4096 }, retryAfter: TimeSpan.FromMilliseconds(500));
        var conversation = new SignalingConversation(options, directory, peer, connection, stage =>
        {
            if (stage != "peer_payload_forwarded" || udp?.HasRoomForStep(0) == true)
                udp?.Record(stage, connection, peer.Session, peer.Account, "backend");
            Milestone(stage);
            if (stage == "peer_payload_forwarded")
            {
                if (++forwarded > 16 && forwarded % 100 != 0) return;
            }
            Audit(stage, connection, peer.Session, peer.Account, new JsonObject { ["forwarded"] = forwarded });
        }, payload =>
        {
            payloadRecords++;
            if (payload.SecondaryLength > 0) secondaryPayloads++;
            if (payload.PeerPrimary is { } primary && peerSampling.Observe(primary))
                Audit("peer_primary_observed", connection, peer.Session, peer.Account,
                    new JsonObject { ["payloadRecords"] = payloadRecords, ["outcome"] = payload.Outcome, ["primary"] = primary.ToJson() });

            if (payload.Outcome != "queued" || payloadRecords <= 32 || payloadRecords % 100 == 0
                || payload.SecondaryLength > 0 && secondaryPayloads <= 8)
                Audit("peer_payload_observed", connection, peer.Session, peer.Account,
                    new JsonObject { ["payloadRecords"] = payloadRecords, ["secondaryPayloads"] = secondaryPayloads, ["payload"] = payload.ToJson() });
        }, udp);
        var buffer = new byte[transport.GetReceiveLimit()];
        long lastPacket = Stopwatch.GetTimestamp();
        long lastSummary = lastPacket;
        void Send(IEnumerable<WireDatagram> datagrams, SignalingDelivery? delivery = null)
        {
            foreach (var packet in datagrams)
            {
                if (packet.Bytes.Length > transport.GetSendLimit()) throw new WireFormatException("Encoded packet exceeds DTLS send limit.");
                if (packet.Attempt > 20) throw new WireFormatException("Reliable packet retry budget exhausted.");
                if (delivery is not null && udp is { Enabled: true } && (delivery.Descriptor & 8) != 0)
                    deliveries[packet.Sequence] = delivery;
                var origin = delivery ?? deliveries.GetValueOrDefault(packet.Sequence);
                if (remote is not null && udp is { IsFullDetail: true })
                    activeSends[remote.ToString()] = (origin?.ForwardingId, packet.Sequence, packet.Attempt);
                var sending = Stopwatch.GetTimestamp();
                try { transport.Send(packet.Bytes.Span); }
                catch (IOException error)
                {
                    udp?.Record("packet_send_failed", connection, peer.Session, origin?.SenderAccount ?? "backend",
                        peer.Account, origin?.ForwardingId, new JsonObject { ["sequence"] = packet.Sequence, ["attempt"] = packet.Attempt, ["reason"] = error.GetType().Name });
                    throw;
                }
                finally
                {
                    if (remote is not null) activeSends.TryRemove(remote.ToString(), out _);
                }
                if (packet.IsRetransmission ? udp?.HasRoom(packet.Bytes.Length) == true : udp?.HasRoomForStep(packet.Bytes.Length) == true)
                    udp.Record(packet.IsRetransmission ? "packet_retransmitted" : "packet_sent", connection,
                    peer.Session, origin?.SenderAccount ?? "backend", peer.Account, origin?.ForwardingId,
                    new JsonObject { ["sequence"] = packet.Sequence, ["attempt"] = packet.Attempt, ["remoteAddress"] = remote?.Address.ToString(), ["remotePort"] = remote?.Port },
                    packet.Bytes, "wire_out");
                if (packet.IsRetransmission) timing.Retransmissions++;
                if (detailed.IsActive)
                {
                    timing.Send.AddSince(sending);
                    detailed.Write("signalingPlaintext", new JsonObject
                    {
                        ["direction"] = "backendToClient", ["connection"] = connection, ["session"] = peer.Session, ["account"] = peer.Account,
                        ["payload"] = DetailedTrafficLog.Payload(packet.Bytes.Span)
                    }, packet.Bytes.Length);
                }
                sent++;
                if (sent <= 32 || packet.IsRetransmission && packet.Attempt is 2 or 5 or 10)
                    Audit("packet_sent", connection, peer.Session, peer.Account,
                        new JsonObject { ["sequence"] = packet.Sequence, ["bytes"] = packet.Bytes.Length, ["attempt"] = packet.Attempt, ["retainedPacketCount"] = wire.RetainedPacketCount });
            }
        }
        try
        {
            var backlog = false;
            Audit("dtls_authenticated", connection, peer.Session, peer.Account, new JsonObject { ["number"] = peer.Number });
            while (!stopping.IsCancellationRequested && !conversation.HasLeft && directory.IsAttached(peer.Session, peer.Account, connection))
            {
                int length = transport.ReceivePending(buffer, 0, buffer.Length);
                if (length < 0 && info.WaitForActivity(backlog ? 0 : 100))
                    length = transport.Receive(buffer, 0, buffer.Length, 1);
                backlog = false;
                var active = detailed.IsActive;
                if (length > 0)
                {
                    var processing = Stopwatch.GetTimestamp();
                    var arrived = info.LastArrival();
                    if (active)
                    {
                        if (arrived != 0) timing.Receive.Add(Stopwatch.GetElapsedTime(arrived, processing).TotalMilliseconds);
                        detailed.Write("signalingPlaintext", new JsonObject
                        {
                            ["direction"] = "clientToBackend", ["connection"] = connection, ["session"] = peer.Session, ["account"] = peer.Account,
                            ["payload"] = DetailedTrafficLog.Payload(buffer.AsSpan(0, length))
                        }, length);
                    }
                    if (udp?.HasRoomForStep(length) == true) udp.Record("plaintext_received", connection, peer.Session, peer.Account, "backend",
                        bytes: buffer.AsMemory(0, length), payloadKind: "wire_in");
                    received++;
                    var result = wire.Receive(buffer.AsMemory(0, length));
                    if (udp?.HasRoomForStep(0) == true) udp.Record("packet_parsed", connection, peer.Session, peer.Account, "backend",
                        details: new JsonObject { ["sequence"] = result.Packet.Sequence, ["isDuplicate"] = result.IsDuplicate, ["assembledApplications"] = result.Applications.Count,
                            ["bufferedFragmentCount"] = wire.BufferedFragmentCount, ["bufferedBytes"] = wire.BufferedBytes });
                    if (active)
                        foreach (var roundTrip in result.RoundTrips) timing.RoundTrip.Add(roundTrip.TotalMilliseconds);
                    foreach (var sequence in result.AcknowledgedSequences)
                    {
                        deliveries.Remove(sequence, out var original);
                        if (udp?.HasRoomForStep(0) == true) udp.Record("packet_acknowledged", connection, peer.Session, peer.Account, "backend", original?.ForwardingId,
                            new JsonObject { ["sequence"] = sequence, ["originalSender"] = original?.SenderAccount, ["meaning"] = "transport_acknowledged_not_gameplay_processed" });
                    }
                    directory.Touch(peer.Session, peer.Account, connection);
                    lastPacket = Stopwatch.GetTimestamp();
                    if (received <= 64)
                        Audit("packet_received", connection, peer.Session, peer.Account, new JsonObject
                        {
                            ["bytes"] = length, ["class"] = result.Packet.Class, ["sequence"] = result.Packet.Sequence, ["isDuplicate"] = result.IsDuplicate,
                            ["types"] = Convert.ToBase64String(result.Packet.Contents.Select(c => c.Type).ToArray()),
                            ["fragments"] = result.Packet.Contents.OfType<WireFragment>().Select(f => new JsonObject { ["descriptor"] = f.Descriptor, ["offset"] = f.Offset, ["length"] = f.Data.Length, ["isFinal"] = f.IsFinal }).ToJsonArray(),
                            ["applications"] = result.Applications.Select(a => new JsonObject { ["family"] = a.Family, ["operation"] = a.Operation, ["qualifier"] = a.Qualifier, ["routing"] = a.Routing, ["auxiliary"] = a.Auxiliary, ["bytes"] = a.Body.Length }).ToJsonArray()
                        });
                    Send(result.Outgoing);
                    foreach (var item in result.Contents.Where(c => c is WireControl or WireSettings))
                    {
                        var replies = conversation.Control(item);
                        if (replies.Count != 0)
                            Send(wire.SendContent(replies, item.Type == 3 ? (byte)0x80 : item.Type is 0x12 or 0x14 ? (byte)0x81 : (byte)0x40));
                    }
                    foreach (var application in result.Applications)
                    {
                        var forwardingId = udp is { Enabled: true } ? Guid.NewGuid().ToString("N") : null;
                        if (udp?.HasRoomForStep(application.Body.Length) == true) udp.Record("application_received", connection, peer.Session, peer.Account, "backend", forwardingId,
                            new JsonObject { ["family"] = application.Family, ["operation"] = application.Operation, ["qualifier"] = application.Qualifier, ["routing"] = application.Routing, ["auxiliary"] = application.Auxiliary,
                                ["completingPacketSequence"] = result.Packet.Sequence }, application.Body,
                            application.Family == 1 ? "registration" : "bytes");
                        conversation.Application(application.Family, application.Operation, application.Qualifier, application.Body, forwardingId, arrived);
                        if (conversation.HasLeft) break;
                    }
                    if (active) timing.Processing.AddSince(processing);
                }
                if (Stopwatch.GetElapsedTime(lastPacket) > TimeSpan.FromSeconds(options.IdleTimeoutSeconds))
                    throw new WireFormatException("Authenticated connection idle deadline exceeded.");
                if (wire.IsBound)
                {
                    if (active) timing.Observe(directory.DeliveryStatus(peer.Session, peer.Account, connection));
                    int drained = 0;
                    while (drained++ < 32 && directory.Dequeue(peer.Session, peer.Account, connection) is { } item)
                    {
                        if (active) timing.DeliveryQueue.AddSince(item.QueuedAt);
                        if (udp?.HasRoomForStep(item.Body.Length) == true) udp.Record("delivery_dequeued", connection, peer.Session, item.SenderAccount ?? "backend", peer.Account,
                            item.ForwardingId, new JsonObject { ["family"] = item.Family, ["operation"] = item.Operation, ["qualifier"] = item.Qualifier, ["descriptor"] = item.Descriptor }, item.Body);
                        Send(wire.SendApplication(new(item.Family, item.Operation, item.Qualifier, 0, 0, item.Body), item.Descriptor), item);
                        if (active && item.ArrivedAt != 0) timing.ForwardTotal.AddSince(item.ArrivedAt);
                    }
                    backlog = drained > 32;
                    Send(wire.Tick());
                }
                if (Stopwatch.GetElapsedTime(lastSummary) > TimeSpan.FromSeconds(5))
                {
                    if (active) detailed.Write("signalingTiming", timing.Report(connection, peer, LatencyWindow.ElapsedMs(lastSummary), received, sent, forwarded, final: false));
                    else
                    {
                        timing.Observe(directory.DeliveryStatus(peer.Session, peer.Account, connection));
                        timing.Reset(received, sent, forwarded);
                    }
                    Audit("traffic_summary", connection, peer.Session, peer.Account,
                        new JsonObject { ["received"] = received, ["sent"] = sent, ["forwarded"] = forwarded, ["payloadRecords"] = payloadRecords, ["secondaryPayloads"] = secondaryPayloads, ["retainedPacketCount"] = wire.RetainedPacketCount, ["bufferedFragmentCount"] = wire.BufferedFragmentCount, ["bufferedBytes"] = wire.BufferedBytes });
                    lastSummary = Stopwatch.GetTimestamp();
                }
            }
            if (conversation.HasLeft) closeReason = "left";
        }
        catch (WireFormatException exception)
        {
            closeReason = "protocol_rejected: " + exception.Message;
            udp?.Record("protocol_rejected", connection, peer.Session, peer.Account, "backend", details: new JsonObject { ["reason"] = exception.Message });
            Audit("protocol_rejected", connection, peer.Session, peer.Account, new JsonObject { ["reason"] = exception.Message, ["received"] = received, ["sent"] = sent });
        }
        catch (IOException exception)
        {
            closeReason = "transport_closed";
            udp?.Record("dtls_closed", connection, peer.Session, peer.Account, "backend", details: new JsonObject { ["reason"] = exception.GetType().Name });
            Audit("dtls_closed", connection, peer.Session, peer.Account, new JsonObject { ["reason"] = exception.GetType().Name, ["received"] = received, ["sent"] = sent });
        }
        catch (Exception exception)
        {
            closeReason = exception.GetType().Name;
            udp?.Record(stopping.IsCancellationRequested ? "association_cancelled" : "association_faulted",
                connection, peer.Session, peer.Account, "backend", details: new JsonObject { ["reason"] = exception.GetType().Name });
            throw;
        }
        finally
        {
            directory.Disconnect(peer.Session, peer.Account, connection, conversation.HasLeft ? "member_left" : "connection_lost");
            detailed.Write("signalingTiming", timing.Report(connection, peer, LatencyWindow.ElapsedMs(lastSummary), received, sent, forwarded, final: true));
            detailed.Write("signalingClosed", new JsonObject { ["connection"] = connection, ["session"] = peer.Session, ["account"] = peer.Account,
                ["reason"] = stopping.IsCancellationRequested ? "server_stopping" : closeReason, ["connectedMs"] = LatencyWindow.ElapsedMs(authenticated),
                ["received"] = received, ["sent"] = sent, ["forwarded"] = forwarded, ["unacknowledgedPackets"] = wire.RetainedPacketCount });
            udp?.Record("association_closed", connection, peer.Session, peer.Account, "backend",
                details: new JsonObject { ["received"] = received, ["sent"] = sent, ["forwarded"] = forwarded, ["cancelled"] = stopping.IsCancellationRequested,
                    ["unacknowledgedPackets"] = wire.RetainedPacketCount, ["pendingDeliveryCorrelations"] = deliveries.Count });
            Audit("association_closed", connection, peer.Session, peer.Account, new JsonObject { ["received"] = received, ["sent"] = sent, ["forwarded"] = forwarded, ["payloadRecords"] = payloadRecords, ["secondaryPayloads"] = secondaryPayloads });
        }
        if (!stopping.IsCancellationRequested && options.CloseGracePeriod > TimeSpan.Zero)
        {
            var deadline = DateTimeOffset.UtcNow + options.CloseGracePeriod;
            while (DateTimeOffset.UtcNow < deadline && !stopping.IsCancellationRequested)
            {
                try
                {
                    if (wire.IsBound) Send(wire.Tick());
                    var length = transport.Receive(buffer, 0, buffer.Length, 50);
                    if (length > 0)
                    {
                        udp?.Record("close_grace_received", connection, peer.Session, peer.Account, "backend",
                            bytes: buffer.AsMemory(0, length), payloadKind: "wire_in");
                        detailed.Write("signalingPlaintext", new JsonObject
                        {
                            ["direction"] = "clientToBackend", ["connection"] = connection, ["session"] = peer.Session, ["account"] = peer.Account,
                            ["payload"] = DetailedTrafficLog.Payload(buffer.AsSpan(0, length))
                        }, length);
                    }
                }
                catch { break; }
            }
        }
    }

    private void Audit(string stage, string? connection, string? session, string? account, JsonObject details)
    {

        if (!audits.Writer.TryWrite(new JsonObject { ["type"] = "signaling", ["timestampUtc"] = DateTimeOffset.UtcNow,
            ["stage"] = stage, ["connection"] = connection, ["session"] = session, ["account"] = account, ["details"] = details, ["droppedAuditRecords"] = Interlocked.Read(ref droppedAuditRecords) }))
            Interlocked.Increment(ref droppedAuditRecords);
    }

    private async Task WriteAudit()
    {
        await foreach (var record in audits.Reader.ReadAllAsync()) await log.WriteAsync(record);
    }
}
