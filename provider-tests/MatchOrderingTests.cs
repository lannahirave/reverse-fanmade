using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ReVerse.Capture.Capturing;
using ReVerse.Capture.Matchmaking;
using ReVerse.Capture.Protocol;
using ReVerse.Capture.Signaling;
using ReVerse.Traffic;

namespace Provider.Tests;

internal static class MatchOrderingTests
{
    internal static async Task Run()
    {
        foreach (var failResponse in new[] { false, true }) await HeldResponse(failResponse);
    }

    private static async Task HeldResponse(bool failResponse)
    {
        var folder = Path.Combine(Path.GetTempPath(), "reverse-ordering-" + Guid.NewGuid().ToString("N"));
        using var log = new RequestLog(folder);
        using var detailed = new DetailedTrafficLog(folder);
        var state = new GameState();
        var hub = new NotificationHub(log, state, detailed);
        var options = new MatchmakingOptions { ExperimentalSessionProtocol = true, Rulesets = { ["test"] = 2 } };
        var signaling = new SignalingOptions { Enabled = false };
        using var coordinator = new MatchmakingCoordinator(options, hub, new(), signaling, new(signaling), detailed);
        var endpoints = new MatchmakingEndpoints(coordinator, state, log);
        using var services = new ServiceCollection().AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Relay:Enabled"] = "true" }).Build()).BuildServiceProvider();
        using var first = new TestSocket();
        using var second = new TestSocket();
        var connections = new[] { Connect(hub, coordinator, first, "first"), Connect(hub, coordinator, second, "second") };
        await first.Until("session_assign");
        await second.Until("session_assign");
        await coordinator.StartAsync(CancellationToken.None);
        try
        {
            var held = new HeldBody();
            var firstRequest = endpoints.HandleAsync(Request(services, "first", held));
            await held.Reached.WaitAsync(TimeSpan.FromSeconds(5));
            await endpoints.HandleAsync(Request(services, "second", new MemoryStream()));
            await Task.Delay(700);
            Assert.That(!first.Seen("matchmaking:offers:created") && !second.Seen("matchmaking:offers:created"),
                "a match was offered before the ticket response was written");
            if (failResponse)
            {
                held.Release.SetException(new IOException("response failed"));
                var failed = false;
                try { await firstRequest; }
                catch (IOException) { failed = true; }
                Assert.That(failed, "a failed response is still reported");
            }
            else
            {
                held.Release.SetResult();
                await firstRequest;
            }
            await first.Until("matchmaking:offers:created");
            await second.Until("matchmaking:offers:created");
        }
        finally
        {
            await coordinator.StopAsync(CancellationToken.None);
            first.Abort();
            second.Abort();
            await Task.WhenAll(connections);
        }
    }

    internal static async Task Bots()
    {
        var folder = Path.Combine(Path.GetTempPath(), "reverse-bots-" + Guid.NewGuid().ToString("N"));
        using var log = new RequestLog(folder);
        using var detailed = new DetailedTrafficLog(folder);
        using var services = new ServiceCollection().AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Relay:Enabled"] = "true" }).Build()).BuildServiceProvider();

        await Queue(3, 0, async (search, sockets, host) =>
        {
            await search("bot-1", true);
            await search("bot-2", true);
            await Task.Delay(2500);
            Assert.That(!sockets("bot-1").Seen("offers:created") && !sockets("bot-2").Seen("offers:created"), "bots were matched without a player");
            Assert.That(!sockets("bot-1").Seen("tickets:timedOut"), "a waiting bot was sent away");
            await search("ann", false);
            foreach (var account in new[] { "ann", "bot-1", "bot-2" }) await sockets(account).Until("offers:created");
            Assert.That(host("ann") == "ann", "the player does not host");
        });
        await Queue(2, 1, async (search, sockets, host) =>
        {
            await search("bot-1", true);
            await search("ann", false);
            await Task.Delay(500);
            Assert.That(!sockets("ann").Seen("offers:created"), "a bot took a place before another player had time to come");
            await search("ben", false);
            await sockets("ben").Until("offers:created");
            await sockets("ann").Until("offers:created");
            Assert.That(host("ben") == "ann", "the first player does not host");
            Assert.That(!sockets("bot-1").Seen("offers:created"), "a bot was preferred to a player");
        });
        await Queue(6, 1, async (search, sockets, host) =>
        {
            await search("ann", false);
            await search("bot-1", true);
            await sockets("ann").Until("offers:created");
            await sockets("bot-1").Until("offers:created");
            Assert.That(host("bot-1") == "ann", "the player does not host a small match");
        });

        async Task Queue(int players, int wait, Func<Func<string, bool, Task>, Func<string, TestSocket>, Func<string, string>, Task> scenario)
        {
            var state = new GameState();
            var hub = new NotificationHub(log, state, detailed);
            var options = new MatchmakingOptions { ExperimentalSessionProtocol = true, Rulesets = { ["test"] = players },
                PartialMatchWaitSeconds = wait, TicketLifetimeSeconds = 2 };
            var signaling = new SignalingOptions { Enabled = false };
            using var coordinator = new MatchmakingCoordinator(options, hub, new(), signaling, new(signaling), detailed);
            var endpoints = new MatchmakingEndpoints(coordinator, state, log);
            var sockets = new Dictionary<string, TestSocket>();
            var connections = new List<Task>();
            await coordinator.StartAsync(CancellationToken.None);
            try
            {
                await scenario(async (account, bot) =>
                {
                    var socket = sockets[account] = new();
                    connections.Add(Connect(hub, coordinator, socket, account));
                    await socket.Until("session_assign");
                    var request = Request(services, account, new MemoryStream(), bot);
                    await endpoints.HandleAsync(request);
                    Assert.That(request.Response.StatusCode == 200, "a ticket was refused");
                }, account => sockets[account], account =>
                {
                    var session = sockets[account].Text("offers:created", "gameSessionId");
                    return coordinator.SessionRequest(account, account, "/v1/gameSession", "GET", [session], null, new())
                        ["gameSessions"]![0]!["representative"]!["accountId"]!.GetValue<string>();
                });
            }
            finally
            {
                await coordinator.StopAsync(CancellationToken.None);
                foreach (var socket in sockets.Values) socket.Abort();
                await Task.WhenAll(connections);
            }
        }
    }

    internal static Task Connect(NotificationHub hub, MatchmakingCoordinator coordinator, TestSocket socket, string account)
    {
        var context = new DefaultHttpContext();
        context.Features.Set<IHttpWebSocketFeature>(socket);
        return hub.RunAsync(context, account, () => coordinator.Disconnected(account));
    }

    private static HttpContext Request(IServiceProvider services, string account, Stream response, bool bot = false)
    {
        var body = new JsonObject
        {
            ["rulesetName"] = "test", ["useCrossPlay"] = false, ["groupName"] = "public", ["ticketAttributes"] = new JsonArray(),
            ["players"] = new JsonArray(new JsonObject { ["accountId"] = account, ["playerAttributes"] = bot ? new JsonArray(new JsonObject { ["name"] = "MR", ["type"] = "NUMBER", ["value"] = "2000" }) : new JsonArray() }),
            ["playarea"] = new JsonObject { ["name"] = "local", ["regions"] = new JsonArray(new JsonObject { ["name"] = "lan" }) }
        };
        var context = new DefaultHttpContext { RequestServices = services };
        context.Items[typeof(RelayIdentity)] = new SteamIdentity(account, account);
        context.Request.Method = "POST";
        context.Request.Path = "/v1/matchmaking/ticket";
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body.ToJsonString()));
        if (bot) context.Request.Headers["X-Relay-Bot"] = "1";
        context.Response.Body = response;
        return context;
    }

    private sealed class HeldBody : MemoryStream
    {
        private readonly TaskCompletionSource reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal Task Reached => reached.Task;
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            reached.TrySetResult();
            await Release.Task;
        }
    }

    internal sealed class TestSocket : WebSocket, IHttpWebSocketFeature
    {
        private readonly Channel<string> sent = Channel.CreateUnbounded<string>();
        private readonly List<string> messages = [];
        private readonly CancellationTokenSource aborted = new();
        private bool assigned;

        public bool IsWebSocketRequest => true;
        public Task<WebSocket> AcceptAsync(WebSocketAcceptContext context) => Task.FromResult<WebSocket>(this);
        public override WebSocketCloseStatus? CloseStatus => null;
        public override string? CloseStatusDescription => null;
        public override string? SubProtocol => null;
        public override WebSocketState State => aborted.IsCancellationRequested ? WebSocketState.Aborted : WebSocketState.Open;

        internal bool Seen(string text)
        {
            while (sent.Reader.TryRead(out var message)) messages.Add(message);
            return messages.Any(message => message.Contains(text, StringComparison.Ordinal));
        }

        internal string Text(string message, string field)
        {
            Seen(message);
            var text = messages.Last(m => m.Contains(message, StringComparison.Ordinal));
            var start = text.IndexOf($"\"{field}\":\"", StringComparison.Ordinal) + field.Length + 4;
            return text[start..text.IndexOf('"', start)];
        }

        internal async Task Until(string text)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            while (!Seen(text)) await sent.Reader.WaitToReadAsync(timeout.Token);
        }

        public override async Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken)
        {
            if (!assigned)
            {
                assigned = true;
                var length = Encoding.UTF8.GetBytes("""{"command":"session_assign","args":{}}""", buffer);
                return new(length, WebSocketMessageType.Text, true);
            }
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, aborted.Token);
            await Task.Delay(Timeout.Infinite, linked.Token);
            throw new OperationCanceledException();
        }

        public override Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType type, bool endOfMessage, CancellationToken cancellationToken)
        {
            sent.Writer.TryWrite(Encoding.UTF8.GetString(buffer));
            return Task.CompletedTask;
        }

        public override void Abort() => aborted.Cancel();
        public override Task CloseAsync(WebSocketCloseStatus status, string? description, CancellationToken cancellationToken) => Task.CompletedTask;
        public override Task CloseOutputAsync(WebSocketCloseStatus status, string? description, CancellationToken cancellationToken) => Task.CompletedTask;
        public override void Dispose() { }
    }
}
