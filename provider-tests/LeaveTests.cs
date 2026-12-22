using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using ReVerse.Capture.Capturing;
using ReVerse.Capture.Matchmaking;
using ReVerse.Capture.Protocol;
using ReVerse.Capture.Signaling;
using ReVerse.Traffic;

namespace Provider.Tests;

internal static class LeaveTests
{
    internal static void Directory()
    {
        using (var room = new Room())
        {
            Assert.That(!room.Directory.Leave(Room.Session, "bob", "carol"), "left a session that is not running");
            room.Ready();
            Assert.That(!room.Directory.Leave(Room.Session, "carol", "carol") && !room.Directory.Leave(Room.Session, "bob", "outsider")
                && !room.Directory.Leave(Room.Session, "outsider", "carol"), "invalid departure accepted");
            room.Empty();
            Assert.Throws<WireFormatException>(() => room.Conversations["bob"].Application(1, 2, 1, new byte[] { 0 }), "malformed leave accepted");
            room.Conversations["bob"].Application(1, 2, 1, Array.Empty<byte>());
            Assert.That(room.Conversations["bob"].HasLeft && !room.Conversations["alice"].HasLeft, "leave message not recognized");
            Assert.That(room.Directory.Leave(Room.Session, "bob", "carol"), "departure rejected");
            foreach (var account in new[] { "alice", "carol" })
            {
                var notice = Assert.NotNull(room.Take(account), "missing departure notice");
                Assert.That(notice is { Family: 3, Operation: 2, Qualifier: 0x10, IsReliable: true }, "departure notice envelope");
                Assert.Bytes([.. Bytes.Text(Room.Session), 0, 2], notice.Body, "departure notice layout");
            }
            room.Directory.Detach(Room.Session, "bob", Room.Connection("bob"));
            Assert.That(room.Directory.IsActive(Room.Session), "a departed connection ended the session");
            Assert.That(room.Directory.Leave(Room.Session, "carol", "alice"), "representative departure rejected");
            Assert.That(room.Take("alice") is { Family: 3, Operation: 2 }, "missing representative departure notice");
            Assert.That(room.Directory.Current(Room.Session, "alice", Room.Connection("alice")) is { Representative: 1, Peers.Count: 1 },
                "representative was not replaced");
            room.Conversations["alice"].Application(4, 1, 0x10, Bytes.Route([2, 3], Bytes.Block(0x01020304, 0xaabbccdd)));
            Assert.That(room.PayloadAudits[^1].Outcome == "stale_topology_dropped" && room.Directory.IsActive(Room.Session),
                "packets in flight to several departed players were rejected");
        }

        using (var room = new Room(members: [new("carol", 7), new("alice", 1), new("bob", 7)]))
        {
            room.Ready();
            for (var i = 0; i < 128; i++) room.Directory.Queue(Room.Session, "alice", new(4, 1, 0x10, [1], 0x42));
            Assert.That(room.Directory.Leave(Room.Session, "bob", "carol") && room.Directory.IsActive(Room.Session),
                "a full recipient queue ended the session during a departure");
        }

        var options = Room.NewOptions();
        var directory = new SignalingDirectory(options);
        directory.SetListening(true);
        directory.Allocate(Room.Session, "carol", [new("carol", 7), new("alice", 1), new("bob", 7)], DateTimeOffset.UtcNow.AddSeconds(30));
        var removed = false;
        SignalingConversation? sender = null;
        foreach (var account in new[] { "alice", "bob", "carol" })
        {
            var credential = Credential.From(directory.Descriptor(Room.Session, account)!);
            var snapshot = directory.Attach(credential.IdentityBytes, account, () =>
            {
                if (account == "bob" && sender is not null && !removed) { removed = true; directory.Leave(Room.Session, "carol", "bob"); }
            })!;
            directory.Register(Room.Session, account, account, credential.SecretBytes, new(1, 1, 2, []));
            if (account != "alice") continue;
            var conversation = new SignalingConversation(options, directory, snapshot, account, _ => { });
            foreach (var control in new WireContent[] { new WireControl(3, []), new WireSettings([new(0, 5000), new(1, 3), new(2, 25)]),
                new WireControl(0x12, [1, 1]), new WireControl(0x14, [1]) }) conversation.Control(control);
            conversation.Application(1, 1, 1, Bytes.Sized(credential.SecretBytes));
            sender = conversation;
        }
        removed = false;
        directory.Activate(Room.Session);
        var departing = Assert.NotNull(sender, "sender");
        directory.Dequeue(Room.Session, "bob", "bob");
        departing.Application(4, 1, 0x10, Bytes.Route([2, 3], Bytes.Block(1, 7)));
        Assert.That(removed && directory.IsActive(Room.Session), "a player leaving during a delivery disconnected the sender");
    }

    internal static void NumberReuse()
    {
        using var room = new Room();
        room.Ready();
        SignalingMember[] staying = [new("carol", 0x10203040), new("alice", 0x01020304)];
        ushort Join(uint nonce)
        {
            Assert.That(room.Directory.Replace(Room.Session, "carol", [.. staying, new("guest", nonce)], DateTimeOffset.UtcNow.AddMinutes(1)), "join rejected");
            return room.Directory.Current(Room.Session, "alice", Room.Connection("alice"))!.Peers.Single(p => p.Account == "guest").Number;
        }
        void Depart() => Assert.That(room.Directory.Replace(Room.Session, "carol", staying, DateTimeOffset.UtcNow.AddMinutes(1)), "departure rejected");
        void Send(uint nonce) => room.Conversations["alice"].Application(4, 1, 0x10, Bytes.Route([2], Bytes.Block(0x01020304, nonce)));

        Depart();
        for (uint i = 4; i <= 10; i++)
        {
            Assert.That(Join(i) == i, "a number was used again while others had never been used");
            Depart();
        }
        Assert.That(Join(99) == 2, "the number that has been free for longest was not used");
        Send(0xaabbccdd);
        Assert.That(room.PayloadAudits[^1].Outcome == "stale_topology_dropped" && room.Directory.IsActive(Room.Session),
            "a packet for the former owner of a number disconnected its sender");
        Assert.Throws<WireFormatException>(() => Send(0x55555555), "a nonce that nobody had was accepted");
    }

    internal static async Task Run()
    {
        foreach (var exit in new[] { "leave", "leave-host", "protocol", "protocol-host", "silent", "notifications", "request", "request-host", "search-again" })
        {
            try { await Scenario(exit); }
            catch (Exception error) { throw new InvalidOperationException("scenario " + exit, error); }
        }
    }

    private static int FreePort()
    {
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)socket.LocalEndPoint!).Port;
    }

    private static JsonObject Ticket(string account) => new()
    {
        ["rulesetName"] = "test", ["useCrossPlay"] = false, ["groupName"] = "public", ["ticketAttributes"] = new JsonArray(),
        ["players"] = new JsonArray(new JsonObject { ["accountId"] = account, ["playerAttributes"] = new JsonArray() }),
        ["playarea"] = new JsonObject { ["name"] = "local", ["regions"] = new JsonArray(new JsonObject { ["name"] = "lan" }) }
    };

    private static async Task Scenario(string exit)
    {
        var accounts = new[] { "alice", "bob", "carol" };
        var signaling = Room.NewOptions();
        signaling.Port = signaling.PublicPort = FreePort();
        signaling.IdleTimeoutSeconds = 5;
        var directory = new SignalingDirectory(signaling);
        var folder = Path.Combine(Path.GetTempPath(), "reverse-leave-" + Guid.NewGuid().ToString("N"));
        using var log = new RequestLog(folder);
        using var detailed = new DetailedTrafficLog(folder);
        var hub = new NotificationHub(log, new GameState(), detailed);
        var registry = new GameSessionRegistry();
        var options = new MatchmakingOptions { ExperimentalSessionProtocol = true, Rulesets = { ["test"] = 3 } };
        using var provider = new SignalingProvider(signaling, directory, log, detailed, NullLogger<SignalingProvider>.Instance);
        using var coordinator = new MatchmakingCoordinator(options, hub, registry, signaling, directory, detailed);
        var sockets = accounts.ToDictionary(a => a, _ => new MatchOrderingTests.TestSocket());
        var connections = accounts.ToDictionary(a => a, a => MatchOrderingTests.Connect(hub, coordinator, sockets[a], a));
        var clients = new Dictionary<string, ProviderPeer>();
        JsonObject Call(string account, string method, string path, JsonObject? body = null, string? id = null) =>
            coordinator.SessionRequest(account, account, path, method, id is null ? [] : [id], null, body ?? new());
        try
        {
            await provider.StartAsync(CancellationToken.None);
            await coordinator.StartAsync(CancellationToken.None);
            foreach (var account in accounts)
            {
                await sockets[account].Until("session_assign");
                coordinator.Activate(coordinator.Submit(account, Ticket(account))["ticketId"]!.GetValue<string>());
            }
            foreach (var account in accounts) await sockets[account].Until("matchmaking:offers:created");
            var session = registry.Sessions.Keys.Single();
            var nonce = 0x11u;
            foreach (var account in accounts)
                Call(account, "POST", "/v1/gameSession/member/players", new()
                {
                    ["players"] = new JsonArray(new JsonObject { ["accountId"] = account, ["joinState"] = "JOINED",
                        ["customData1"] = $$"""{"version":1,"nonce":{{nonce++}}}""" }), ["useCrossPlay"] = false
                }, session);
            Call("alice", "PATCH", "/v1/gameSession/signaling", new() { ["signalingTimeoutSeconds"] = 30 }, session);
            foreach (var account in accounts)
            {
                var credential = Credential.From(directory.Descriptor(session, account)!);
                var client = clients[account] = new ProviderPeer(new(IPAddress.Loopback, signaling.Port), credential);
                client.Startup();
                client.SendApplication(1, 1, 1, Bytes.Sized(credential.SecretBytes));
                Assert.That(client.Application() is { Family: 1, Operation: 1 }, "registration reply");
            }
            foreach (var account in accounts) Assert.That(clients[account].Application() is { Family: 3, Operation: 7 }, "readiness");
            var leaver = exit.EndsWith("-host", StringComparison.Ordinal) ? "alice" : "bob";
            var stay = accounts.Where(a => a != leaver).ToArray();
            var notices = new Dictionary<string, WireApplication>();
            void Exchange(string from, string to)
            {
                ushort Number(string account) => checked((ushort)(Array.IndexOf(accounts, account) + 1));
                clients[from].SendApplication(4, 1, 0x10, Bytes.Route([Number(to)], Bytes.Block(0x10u + Number(from), 0x10u + Number(to))), descriptor: 0x32);
                var received = clients[to].Application();
                if (received is { Family: 3, Operation: 2 }) { notices.Add(to, received); received = clients[to].Application(); }
                Assert.That(received is { Family: 4, Operation: 1 }, $"traffic from {from} to {to}");
            }
            Exchange(leaver, stay[0]);
            switch (exit)
            {
                case "leave" or "leave-host": clients[leaver].SendApplication(1, 2, 1, []); break;
                case "protocol" or "protocol-host": clients[leaver].SendApplication(9, 9, 9, []); break;
                case "notifications": sockets[leaver].Abort(); break;
                case "request" or "request-host": Call(leaver, "DELETE", "/v1/gameSession/members", id: session); break;
                case "search-again": coordinator.Submit(leaver, Ticket(leaver)); break;
                case "silent":
                    var timer = Stopwatch.StartNew();
                    while (registry.Sessions[session].Players.Count == 3)
                    {
                        Assert.That(timer.Elapsed < TimeSpan.FromSeconds(9), "a silent player was never removed");
                        Exchange(stay[0], stay[1]);
                        Exchange(stay[1], stay[0]);
                        await Task.Delay(100);
                        Assert.That(registry.Sessions.ContainsKey(session), "a silent player ended the session");
                    }
                    break;
            }
            var expected = new[] { (byte)3, (byte)2, (byte)0x10 };
            foreach (var account in stay)
            {
                if (!notices.Remove(account, out var notice)) notice = clients[account].Application();
                Assert.That(new[] { notice.Family, notice.Operation, notice.Qualifier }.SequenceEqual(expected), $"{account} was not told about the departure");
                Assert.Bytes([.. Bytes.Text(session), 0, (byte)(Array.IndexOf(accounts, leaver) + 1)], notice.Body.Span, "departure notice body");
                await sockets[account].Until("gameSession:member:players:deleted");
                Assert.That(sockets[account].Seen("gameSession:representative:updated") == (leaver == "alice"), "representative notification");
            }
            for (var i = 0; i < 8; i++)
            {
                Exchange(stay[0], stay[1]);
                Exchange(stay[1], stay[0]);
                await Task.Delay(100);
            }
            Assert.That(stay.All(a => !sockets[a].Seen("offers:failed") && !sockets[a].Seen("tickets:failed")), "the match ended for the remaining players");
            var representative = leaver == "alice" ? "bob" : "alice";
            var state = Call(stay[0], "GET", "/v1/gameSession", id: session)["gameSessions"]![0]!;
            Assert.That(state["representative"]!["accountId"]!.GetValue<string>() == representative
                && state["member"]!["players"]!.AsArray().Count == 2, "remaining membership");
            Call(representative, "PATCH", "/v1/gameSession", new() { ["joinDisabled"] = true }, session);
            var missing = false;
            try { Call(leaver, "DELETE", "/v1/gameSession/members", id: session); }
            catch (BadHttpRequestException error) { missing = error.StatusCode == 404; }
            Assert.That(missing, "the departed player is still a member");
            if (exit != "notifications")
            {
                await sockets[leaver].Until("tickets:failed");
                coordinator.Submit(leaver, Ticket(leaver));
            }
            clients[stay[0]].SendApplication(1, 2, 1, []);
            Assert.That(clients[stay[1]].Application() is { Family: 3, Operation: 2 }, "second departure notice");
            Assert.That(registry.Sessions.ContainsKey(session) && directory.IsActive(session), "the last player lost the session");
            clients[stay[1]].SendApplication(1, 2, 1, []);
            for (var i = 0; i < 50 && registry.Sessions.ContainsKey(session); i++) await Task.Delay(20);
            Assert.That(!registry.Sessions.ContainsKey(session) && !directory.IsAlive(session), "an empty session was kept");
        }
        finally
        {
            foreach (var client in clients.Values) client.Dispose();
            await coordinator.StopAsync(CancellationToken.None);
            await provider.StopAsync(CancellationToken.None);
            foreach (var socket in sockets.Values) socket.Abort();
            await Task.WhenAll(connections.Values);
        }
    }
}
