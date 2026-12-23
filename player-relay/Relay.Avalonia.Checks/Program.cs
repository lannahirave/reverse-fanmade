using ReVerse.Relay;
using ReVerse.Relay.Desktop;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;

if (args.Length == 2 && args[0] == "--listen")
{
    var held = new TcpListener(IPAddress.Loopback, int.Parse(args[1]));
    held.Start();
    Console.WriteLine("LISTENING");
    await Task.Delay(Timeout.Infinite);
}

static void Check(bool condition, string name)
{
    if (!condition)
        throw new InvalidOperationException(name);
    Console.WriteLine("PASS " + name);
}

Check(HostAddress.PlayerUrl("10.205.138.26") == "http://10.205.138.26:6080", "player backend URL generated");
Check(HostAddress.PlayerUrl(" play.example.org ") == "http://play.example.org:6080", "a host name is accepted");
foreach (var bad in new[] { null, "", "localhost", "127.0.0.1", "0.0.0.0", "169.254.10.1", "255.255.255.255", "10.0.0", "1234", "http://10.0.0.1", "10.0.0.1:6080", "10.0.0.1 & calc", "a\"b", "a%PATH%", "$(id)" })
{
    try
    {
        HostAddress.Validate(bad);
        Check(false, $"unusable host address refused: {bad ?? "null"}");
    }
    catch (DesktopException exception) when (exception.Code == DesktopErrorCode.InvalidHostAddress)
    {
        Check(true, $"unusable host address refused: {bad ?? "null"}");
    }
}
foreach (var (address, adapter, description, gateway, name, reach) in new[]
         {
             ("10.205.138.26", "ZeroTier One [154a350c8623f717]", "ZeroTier Virtual Port", false, "ZeroTier", AddressReach.Vpn),
             ("10.147.17.5", "ztabcdef12", "", false, "ZeroTier", AddressReach.Vpn),
             ("100.101.102.103", "Tailscale", "Tailscale Tunnel", false, "Tailscale", AddressReach.Vpn),
             ("100.101.102.103", "tailscale0", "", false, "Tailscale", AddressReach.Vpn),
             ("26.14.15.16", "Radmin VPN", "Famatech Radmin VPN Ethernet Adapter", true, "Radmin VPN", AddressReach.Vpn),
             ("26.14.15.16", "Ethernet 3", "Famatech Radmin VPN Ethernet Adapter", true, "Radmin VPN", AddressReach.Vpn),
             ("26.14.15.16", "Ethernet 3", "", true, "Ethernet 3", AddressReach.Vpn),
             ("25.4.5.6", "Hamachi", "LogMeIn Hamachi Virtual Ethernet Adapter", true, "Hamachi", AddressReach.Vpn),
             ("25.4.5.6", "ham0", "", false, "Hamachi", AddressReach.Vpn),
             ("100.90.1.2", "wt0", "WireGuard Tunnel", false, "NetBird", AddressReach.Vpn),
             ("10.126.126.1", "et_1a2b", "", false, "EasyTier", AddressReach.Vpn),
             ("192.168.30.10", "VPN - VPN Client", "VPN Client Adapter - VPN", true, "SoftEther VPN", AddressReach.Vpn),
             ("192.168.30.10", "vpn_vpn", "", false, "SoftEther VPN", AddressReach.Vpn),
             ("10.8.0.2", "Local Area Connection", "TAP-Windows Adapter V9", false, "Local Area Connection", AddressReach.Vpn),
             ("10.66.0.2", "wg0", "", false, "wg0", AddressReach.Vpn),
             ("10.5.0.2", "NordLynx", "NordLynx Tunnel", false, "NordLynx", AddressReach.ThisComputer),
             ("100.70.1.2", "NordLynx", "NordLynx Tunnel", false, "NordLynx", AddressReach.Vpn),
             ("10.2.0.2", "ProtonVPN", "WireGuard Tunnel", false, "ProtonVPN", AddressReach.ThisComputer),
             ("192.168.1.20", "Ethernet", "Realtek PCIe GbE Family Controller", true, "Ethernet", AddressReach.LocalNetwork),
             ("172.31.4.5", "Wi-Fi", "", true, "Wi-Fi", AddressReach.LocalNetwork),
             ("172.26.112.1", "vEthernet (WSL)", "Hyper-V Virtual Ethernet Adapter", false, "vEthernet (WSL)", AddressReach.ThisComputer),
             ("203.0.113.5", "Ethernet", "", true, "Ethernet", AddressReach.Internet)
         })
    Check(HostAddress.Describe(address, adapter, description, gateway) == new HostAddress(address, name, reach), $"{address} on {adapter} ({description}) is {name}, {reach}");
Check(HostAddress.Describe("10.9.0.2", "Friends", "", false, true).Reach == AddressReach.Vpn, "an unknown tunnel with a private address is a VPN");
Check(HostAddress.Describe("203.0.113.9", "Provider", "", true, true).Reach == AddressReach.Internet, "a dial-up connection with a public address is the internet");
var arranged = HostAddress.Arrange(
[
    new("172.26.112.1", "vEthernet (WSL)", AddressReach.ThisComputer), new("192.168.1.20", "Ethernet", AddressReach.LocalNetwork),
    new("10.8.0.2", "wg0", AddressReach.Vpn), new("25.4.5.6", "Hamachi", AddressReach.Vpn), new("100.101.102.103", "Tailscale", AddressReach.Vpn)
]);
Check(string.Join(", ", arranged.Select(address => address.Adapter)) == "Tailscale, Hamachi, wg0, Ethernet", "known VPN apps come first and useless addresses are left out");
Check(HostAddress.Arrange([new("10.5.0.2", "NordLynx", AddressReach.ThisComputer)]).Count == 1, "the only address is always offered");
var addresses = await HostAddress.DetectAsync();
Check(addresses.Select(address => address.Reach).SequenceEqual(addresses.Select(address => address.Reach).Order()), $"addresses of this computer are listed, VPN first: {addresses.Count}");
Check(addresses.All(address => HostAddress.ListenUrl(address.Address) == HostAddress.PlayerUrl(address.Address)), "the backend listens on the chosen address of this computer");
Check(HostAddress.ListenUrl("203.0.113.5") == "http://0.0.0.0:6080" && HostAddress.ListenUrl("play.example.org") == "http://0.0.0.0:6080", "the backend listens on every address when players use one of a router");
Check(addresses.All(address => !HostAddress.IsMissing(address.Address)), "an address of this computer is not reported as missing");
foreach (var gone in new[] { "10.254.253.252", " 192.168.254.253 ", "100.127.254.253", "26.254.253.252" })
    Check(HostAddress.IsMissing(gone), $"{gone.Trim()} is reported as missing from this computer");
foreach (var elsewhere in new[] { "203.0.113.5", "play.example.org", "", "127.0.0.1", null })
    Check(!HostAddress.IsMissing(elsewhere), $"\"{elsewhere}\" is left to the host");

var folder = Path.Combine(Path.GetTempPath(), "Backend Folder");
var command = BackendCommand.Build(folder, "10.205.138.26", 4);
Check(command.Contains("UdpLogging__Enabled=false", StringComparison.Ordinal), "default launch explicitly disables UDP logging");
Check(BackendCommand.Build(folder, "10.205.138.26", 4, true).Contains("UdpLogging__Enabled=true", StringComparison.Ordinal), "allowed UDP logging reaches backend launch command");
Check(!JsonSerializer.Deserialize("{}", RelaySettingsJsonContext.Default.RelaySettings)!.BackendUdpLoggingAllowed, "existing settings do not imply UDP logging permission");
var saved = JsonSerializer.Serialize(new RelaySettings { BackendUdpLoggingAllowed = true }, RelaySettingsJsonContext.Default.RelaySettings);
Check(JsonSerializer.Deserialize(saved, RelaySettingsJsonContext.Default.RelaySettings)!.BackendUdpLoggingAllowed, "UDP logging permission survives settings serialization");
static Dictionary<string, string> Texts(string code)
{
    using var file = typeof(Translation).Assembly.GetManifestResourceStream($"Languages.{code}.json")!;
    using var document = JsonDocument.Parse(file);
    return document.RootElement.EnumerateObject().ToDictionary(text => text.Name, text => text.Value.GetString()!);
}

static string Placeholders(string text) => string.Concat(Regex.Matches(text, @"\{\d\}").Select(match => match.Value).Order());

static string Codes(string search) => string.Join(" ", Language.Search(search).Select(language => language.Code));

var english = Texts("en");
foreach (var language in Language.All)
{
    var texts = Texts(language.Code);
    var translation = Translation.Load(language.Code);
    Check(texts.Keys.SequenceEqual(english.Keys) &&
          texts.All(text => !string.IsNullOrWhiteSpace(text.Value) && Placeholders(text.Value) == Placeholders(english[text.Key])) &&
          translation.GetDesktopErrorText(DesktopErrorCode.InvalidFillWait, null, null) == texts["ErrorInvalidFillWait"] &&
          translation.GetRelayErrorText(RelayErrorCode.AccountSignInFailed, 503) == texts["ErrorAccountSignInFailedFormat"].Replace("{0}", "503") &&
          (translation.PlayTab != english["PlayTab"] || language.Code == "en"),
        $"{language.EnglishName} is complete");
}
var languageFiles = typeof(Translation).Assembly.GetManifestResourceNames().Where(name => name.StartsWith("Languages.", StringComparison.Ordinal));
Check(languageFiles.Order().SequenceEqual(Language.All.Select(language => $"Languages.{language.Code}.json").Order()), "every translation file is a listed language");
var names = Language.All.Skip(1).Select(language => language.EnglishName).ToArray();
Check(Language.All[0].Code == "en" && names.SequenceEqual(names.Order(StringComparer.OrdinalIgnoreCase)), "English is first and the other languages are sorted by name");
Check(Codes("") == string.Join(" ", Language.All.Select(language => language.Code)), "an empty search lists every language");
foreach (var (search, codes) in new[]
         {
             ("german", "de"), ("deut", "de"), ("CESTINA", "cs"), ("turkce", "tr"), ("tieng viet", "vi"), ("україн", "uk"), ("УКР", "uk"), ("日本", "ja"),
             ("한국", "ko"), ("العرب", "ar"), ("farsi", "fa"), ("chinese", "zh zh-hant"), ("chinese trad", "zh-hant"), ("spanish", "es-419 es"),
             ("ozbek", "uz"), ("azerbaycan", "az"), ("ελλην", "el"), ("  polski ", "pl"), ("pt", "pt"), ("landic", "is"), ("klingon", "")
         })
    Check(Codes(search) == codes, $"search \"{search}\" finds {(codes.Length > 0 ? codes : "nothing")}");
foreach (var (tag, code) in new[]
         {
             ("uk-UA", "uk"), ("en-US", "en"), ("zh-CN", "zh"), ("zh-Hans-HK", "zh"), ("zh-Hant-TW", "zh-hant"), ("zh-HK", "zh-hant"), ("nb-NO", "no"), ("nn", "no"),
             ("es-ES", "es"), ("es", "es"), ("es-MX", "es-419"), ("es-419", "es-419"), ("pt-BR", "pt"), ("sr-Latn-RS", "sr"), ("fil-PH", "fil"), ("de_DE", "de"),
             ("xh-ZA", null), ("ku-Arab-IQ", null), ("", null), (null, null)
         })
    Check(Language.Find(tag)?.Code == code, $"language tag \"{tag}\" means {code ?? "no supported language"}");
var systemCulture = CultureInfo.CurrentUICulture;
foreach (var (culture, code) in new[] { ("uk-UA", "uk"), ("ja-JP", "ja"), ("xh-ZA", "en") })
{
    CultureInfo.CurrentUICulture = new CultureInfo(culture);
    var localization = new TranslationService();
    Check(localization.Language.Code == code && !localization.SetLanguage(new RelaySettings().LanguageCode) && localization.Language.Code == code,
        $"without a chosen language a {culture} system starts in {code}");
    Check(localization.SetLanguage("zh-CN") && localization.Language.Code == "zh" && localization.Current.PlayTab == Translation.Load("zh").PlayTab,
        $"a saved language is used on a {culture} system");
}
CultureInfo.CurrentUICulture = systemCulture;

if (OperatingSystem.IsWindows())
{
    var launcher = Path.Combine(Path.GetFullPath(folder), "ReVerse.Capture.exe");
    Check(command.StartsWith("set \"Relay__Enabled=true\" && set \"Steam__Mode=fallback\"", StringComparison.Ordinal), "Windows backend environment generated");
    Check(command.Contains("set \"Matchmaking__Rulesets__match_master=4\"", StringComparison.Ordinal), "Windows match size included");
    Check(command.Contains($"set \"Capture__DetailedLogsControlFile={RelaySettings.DetailedLogsControlFile}\"", StringComparison.Ordinal), "Windows detailed log switch included");
    Check(command.EndsWith($"\"{launcher}\"", StringComparison.Ordinal), "Windows backend executable included and quoted");
}
else if (OperatingSystem.IsLinux())
{
    Check(command.StartsWith("env Relay__Enabled=true Steam__Mode=fallback ", StringComparison.Ordinal), "Linux backend command generated with environment");
    Check(command.Contains("Matchmaking__Rulesets__match_master=4", StringComparison.Ordinal), "Linux match size included");
    Check(command.Contains("Capture__DetailedLogsControlFile=", StringComparison.Ordinal), "Linux detailed log switch included");
    Check(command.EndsWith("./ReVerse.Capture", StringComparison.Ordinal), "Linux backend executable included");
}

try
{
    BackendCommand.Build(folder, "10.205.138.26", 1);
    Check(false, "match size lower bound enforced");
}
catch (ArgumentOutOfRangeException)
{
    Check(true, "match size lower bound enforced");
}

Check(BackendCommand.Build(folder, "10.205.138.26", 50).Contains("match_master=50"), "fifty players are accepted");
try
{
    BackendCommand.Build(folder, "10.205.138.26", 51);
    Check(false, "match size upper bound enforced");
}
catch (ArgumentOutOfRangeException)
{
    Check(true, "match size upper bound enforced");
}

Check(command.Contains("Matchmaking__PartialMatchWaitSeconds=0", StringComparison.Ordinal), "default launch keeps exact match size");
Check(BackendCommand.Build(folder, "10.205.138.26", 6, false, 15).Contains("Matchmaking__PartialMatchWaitSeconds=15", StringComparison.Ordinal), "fill wait reaches backend launch command");
Check(JsonSerializer.Deserialize("{}", RelaySettingsJsonContext.Default.RelaySettings)!.BackendFillWaitSeconds == 15, "fill wait defaults to 15 seconds");
Check(JsonSerializer.Deserialize(JsonSerializer.Serialize(new RelaySettings { BackendFillWaitSeconds = 0 }, RelaySettingsJsonContext.Default.RelaySettings), RelaySettingsJsonContext.Default.RelaySettings)!.BackendFillWaitSeconds == 0, "fill wait survives settings serialization");
foreach (var wait in new[] { -1, BackendCommand.MaxFillWaitSeconds + 1 })
{
    try
    {
        BackendCommand.Build(folder, "10.205.138.26", 6, false, wait);
        Check(false, "fill wait bounds enforced: " + wait);
    }
    catch (ArgumentOutOfRangeException)
    {
        Check(true, "fill wait bounds enforced: " + wait);
    }
}

Check(BackendCommand.Build(folder, "203.0.113.5", 4) is var remote && remote.Contains("Signaling__PublicHost=203.0.113.5", StringComparison.Ordinal)
    && remote.Contains("ASPNETCORE_URLS=http://0.0.0.0:6080", StringComparison.Ordinal), "a public address is announced to players and not bound");
Check(!command.Contains("Access__ApiKey", StringComparison.Ordinal), "default launch sets no server API key");
var generatedKey = BackendCommand.GenerateApiKey();
Check(generatedKey.Length == 32 && generatedKey.All(Uri.IsHexDigit) && generatedKey != BackendCommand.GenerateApiKey(), "generated server API keys are random 32-character keys");
var keyed = BackendCommand.Build(folder, "10.205.138.26", 4, false, 0, "  " + generatedKey + "  ");
Check(OperatingSystem.IsWindows()
        ? keyed.Contains($"set \"Access__ApiKey={generatedKey}\"", StringComparison.Ordinal)
        : keyed.Contains($" Access__ApiKey={generatedKey} ", StringComparison.Ordinal),
    "server API key reaches backend launch command trimmed");
foreach (var badKey in new[] { "short", new string('a', 129), "0123456789abcdef\"&calc", "0123456789abcdef %PATH%", "0123456789abcdef $(id)" })
{
    try
    {
        BackendCommand.Build(folder, "10.205.138.26", 4, false, 0, badKey);
        Check(false, "unsafe or invalid server API key refused: " + badKey.Length);
    }
    catch (DesktopException exception) when (exception.Code == DesktopErrorCode.InvalidServerApiKey)
    {
        Check(true, "unsafe or invalid server API key refused: " + badKey.Length);
    }
}

if (OperatingSystem.IsWindows())
{
    var probe = new TcpListener(IPAddress.Loopback, 0);
    probe.Start();
    var port = ((IPEndPoint)probe.LocalEndpoint).Port;
    probe.Stop();
    var holderStart = new ProcessStartInfo(Environment.ProcessPath!) { RedirectStandardOutput = true, UseShellExecute = false };
    if (Path.GetFileNameWithoutExtension(Environment.ProcessPath!).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        holderStart.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "Relay.Avalonia.Checks.dll"));
    holderStart.ArgumentList.Add("--listen");
    holderStart.ArgumentList.Add(port.ToString());
    using var holder = Process.Start(holderStart)!;
    try
    {
        Check(holder.StandardOutput.ReadLine() == "LISTENING", "port holder started");
        var owners = PortOwners.FindListeners(port);
        Check(owners.Count == 1 && owners[0].ProcessId == holder.Id, "port owner process found");
        Check(PortOwners.FindListeners(port).All(owner => owner.ProcessId != Environment.ProcessId), "own process is never listed as port owner");
        Check(await PortOwners.CloseAsync(owners[0], TimeSpan.FromSeconds(5)), "port owner closed");
        Check(PortOwners.FindListeners(port).Count == 0, "port released after closing owner");
        var reuse = new TcpListener(IPAddress.Loopback, port);
        reuse.Start();
        reuse.Stop();
        Check(true, "port can be bound after closing owner");
    }
    finally
    {
        if (!holder.HasExited)
            holder.Kill();
    }
}

