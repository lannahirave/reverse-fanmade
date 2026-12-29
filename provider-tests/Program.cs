namespace Provider.Tests;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        if (args is ["--udp-tests"]) { UdpLoggingTests.Run(); await NetworkTests.ProviderSmoke(); await NetworkTests.ProviderSmoke(detail: ReVerse.Capture.Logging.UdpLogDetail.Messages); await NetworkTests.ProviderSmoke(failedUdpLog: true); return 0; }
        if (args is ["--logging-tests"]) { LoggingTests.Run(); NotificationLifetimeTests.Run(); return 0; }
        if (args is ["--access-tests"])
        {
            AccessGateTests.Gate(); AccessGateTests.Options();
            Console.WriteLine("PASS access gate");
            return 0;
        }
        if (args is ["--leave-tests"]) { LeaveTests.Directory(); await LeaveTests.Run(); Console.WriteLine("PASS players leaving a running match"); return 0; }
        if (args is ["--full-match-tests"]) { await NetworkTests.FullMatch(); Console.WriteLine("PASS full match"); return 0; }
        if (args is ["--http-probe"]) return await NetworkTests.HttpProbe();
        if (args is ["--emote-tests"])
        {
            EmoteHubTests.Sanitize(); EmoteHubTests.FanOut(); EmoteHubTests.LongPollWakes(); EmoteHubTests.Bounds();
            Console.WriteLine("PASS dance event hub");
            return 0;
        }
        if (args.Length != 0)
        {
            Console.Error.WriteLine("Run without arguments for the provider regression suite.");
            return 2;
        }
        (string Name, Action Run)[] tests =
        [
            ("detailed UDP files and bounded logging", UdpLoggingTests.Run),
            ("notification writer failure cleanup", NotificationLifetimeTests.Run),
            ("rolling JSON logging and failure isolation", LoggingTests.Run),
            ("explicit experimental options and resource bounds", DirectoryTests.Options),
            ("per-account/session credentials, copies and allocation idempotency", DirectoryTests.Credentials),
            ("membership and capacity bounds; removal releases capacity", DirectoryTests.Bounds),
            ("authenticated attachment, duplicate attachment and session revocation", DirectoryTests.AttachAndRevoke),
            ("active membership refresh preserves remaining routes and drops stale routes", DirectoryTests.MembershipRefresh),
            ("single-member reduction preserves the remaining signaling association", DirectoryTests.MembershipReductionToSingle),
            ("bounded reliable queue fails closed", DirectoryTests.QueueBounds),
            ("a leaving player is announced and never ends the remaining session", LeaveTests.Directory),
            ("a number is used again as late as possible, and late packets for its former owner are dropped", LeaveTests.NumberReuse),
            ("membership expansion preserves active peers and credentials", DirectoryTests.MembershipExpansion),
            ("startup gates and observing mode", ConversationTests.Startup),
            ("explicit negative controls emit zero without opening startup gates", ConversationTests.NegativeControls),
            ("all registration orders and fixed registration/readiness bytes", ConversationTests.RegistrationOrders),
            ("registration credential and framing rejection", ConversationTests.BadRegistration),
            ("nonce-pair forwarding, authenticated context/sender and opaque bytes", ConversationTests.Forwarding),
            ("malformed/foreign routes are rejected before any delivery", ConversationTests.BadForwarding),
            ("allowlisted tag/secondary diagnostics including rejected and truncated payloads", ConversationTests.PayloadDiagnostics),
            ("peer primary CRC, all control schemas and copy-only decoding", PeerDiagnosticsTests.Decode),
            ("peer ready/index stream diagnostics, bounds and privacy", PeerDiagnosticsTests.Streams),
            ("peer diagnostics opt-in preserves even malformed primary/secondary forwarding", PeerDiagnosticsTests.Forwarding),
            ("bounded peer diagnostics retain late milestones", PeerDiagnosticsTests.Sampling),
            ("recursive metadata redaction preserves its input", DirectoryTests.Redaction),
            ("dance events: field whitelist and rejection", EmoteHubTests.Sanitize),
            ("dance events: same-session fan-out excludes sender", EmoteHubTests.FanOut),
            ("dance events: long poll wakes on post, renews, times out and cancels", EmoteHubTests.LongPollWakes),
            ("dance events: rate limit and bounded mailbox", EmoteHubTests.Bounds),
            ("access gate: key check", AccessGateTests.Gate),
            ("access gate: option validation", AccessGateTests.Options),
            ("server mode: settings, overrides and the notice", ServerModeTests.Defaults),
            ("server mode: created, kept, chosen and no key", ServerModeTests.Key),
            ("server mode: clear errors", ServerModeTests.Problems),
            ("old log files are deleted after the retention time", ServerModeTests.Cleanup),
        ];
        var failures = 0;
        foreach (var test in tests)
        {
            try { test.Run(); Console.WriteLine($"PASS {test.Name}"); }
            catch (Exception error)
            {
                ++failures;
                Console.Error.WriteLine($"FAIL {test.Name}: {error}");
            }
        }
        try { await DirectoryTests.Deadline(); Console.WriteLine("PASS allocation retries cannot extend admission deadline"); }
        catch (Exception error) { ++failures; Console.Error.WriteLine($"FAIL admission deadline: {error}"); }
        try { await NetworkTests.ProviderSmoke(); Console.WriteLine("PASS real provider: two DTLS clients, startup, registration, forwarding, revocation and logs"); }
        catch (Exception error) { ++failures; Console.Error.WriteLine($"FAIL real provider smoke: {error}"); }
        try { await NetworkTests.MembershipReduction(); Console.WriteLine("PASS real provider single-member reduction preserves the remaining transport"); }
        catch (Exception error) { ++failures; Console.Error.WriteLine($"FAIL real provider single-member reduction: {error}"); }
        try { await NetworkTests.ProviderSmoke(detail: ReVerse.Capture.Logging.UdpLogDetail.Messages); Console.WriteLine("PASS real provider with the default UDP logging detail"); }
        catch (Exception error) { ++failures; Console.Error.WriteLine($"FAIL real provider with the default UDP logging detail: {error}"); }
        try { await NetworkTests.ProviderSmoke(true); Console.WriteLine("PASS real provider copy-only peer diagnostics and persisted ready/CRC observations"); }
        catch (Exception error) { ++failures; Console.Error.WriteLine($"FAIL real peer diagnostics: {error}"); }
        try { await NetworkTests.Timing(); Console.WriteLine("PASS real provider connection, forwarding and close timing"); }
        catch (Exception error) { ++failures; Console.Error.WriteLine($"FAIL real provider timing: {error}"); }
        try { await NetworkTests.FullMatch(); Console.WriteLine("PASS real provider connects a full match and every player hears every other player"); }
        catch (Exception error) { ++failures; Console.Error.WriteLine($"FAIL real provider full match: {error}"); }
        try { await NetworkTests.SilentRecipient(); Console.WriteLine("PASS real provider keeps the session when a recipient goes silent under load"); }
        catch (Exception error) { ++failures; Console.Error.WriteLine($"FAIL real provider silent recipient: {error}"); }
        try { await NetworkTests.RecipientOverflow(); Console.WriteLine("PASS real provider drops only excess game packets and recovers"); }
        catch (Exception error) { ++failures; Console.Error.WriteLine($"FAIL real provider recipient overflow: {error}"); }
        try { await MatchOrderingTests.Bots(); Console.WriteLine("PASS bots wait for players, never host and leave free places to players"); }
        catch (Exception error) { failures++; Console.Error.WriteLine($"FAIL bots in the queue: {error}"); }
        try { await MatchOrderingTests.Run(); Console.WriteLine("PASS matches are offered only after the ticket response ends"); }
        catch (Exception error) { ++failures; Console.Error.WriteLine($"FAIL match ordering: {error}"); }
        try { await LeaveTests.Run(); Console.WriteLine("PASS a running match continues when a player leaves, disconnects or goes silent"); }
        catch (Exception error) { ++failures; Console.Error.WriteLine($"FAIL players leaving a running match: {error}"); }
        try { await NetworkTests.Lifecycle(); Console.WriteLine("PASS real provider disabled/bind-failure/start-stop lifecycle"); }
        catch (Exception error) { ++failures; Console.Error.WriteLine($"FAIL real provider lifecycle: {error}"); }
        try { await NetworkTests.NegativeControls(); Console.WriteLine("PASS real DTLS negative controls send zero without gate 5 or readiness"); }
        catch (Exception error) { ++failures; Console.Error.WriteLine($"FAIL real negative controls: {error}"); }
        Console.WriteLine($"Provider contracts: {tests.Length + 12 - failures} passed, {failures} failed.");
        return failures == 0 ? 0 : 1;
    }
}
