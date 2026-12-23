using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace ReVerse.Relay.Desktop;

public enum AddressReach
{
    Vpn,
    Internet,
    LocalNetwork,
    ThisComputer
}

public sealed record HostAddress(string Address, string Adapter, AddressReach Reach)
{
    private const int BackendPort = 6080;
    private static readonly TimeSpan DetectionTimeout = TimeSpan.FromSeconds(5);
    private static readonly VpnApp[] SharedVpns =
    [
        new("ZeroTier", ["ZeroTier"], "zt"),
        new("Tailscale", ["Tailscale"], "tailscale"),
        new("Radmin VPN", ["Radmin"], null),
        new("Hamachi", ["Hamachi"], "ham"),
        new("NetBird", ["NetBird"], "wt"),
        new("EasyTier", ["EasyTier"], "et_"),
        new("SoftEther VPN", ["SoftEther", "VPN Client Adapter - ", " - VPN Client"], "vpn_"),
        new("Netmaker", ["Netmaker"], "netmaker"),
        new("Nebula", ["Nebula"], "nebula")
    ];
    private static readonly string[] InternetVpns =
        ["NordLynx", "NordVPN", "ProtonVPN", "Proton VPN", "Mullvad", "Surfshark", "ExpressVPN", "CyberGhost", "Windscribe", "Private Internet Access", "Cloudflare"];
    private static readonly string[] OtherVpns = ["WireGuard", "OpenVPN", "TAP-Windows", "Wintun"];
    private static readonly string[] OtherVpnPrefixes = ["wg", "tun", "tap"];

    public static async Task<IReadOnlyList<HostAddress>> DetectAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await Task.Run(Detect, CancellationToken.None).WaitAsync(DetectionTimeout, cancellationToken);
        }
        catch (TimeoutException)
        {
            throw new DesktopException(DesktopErrorCode.DetectionTimedOut);
        }
    }

    public static HostAddress Describe(string address, string adapter, string description, bool hasGateway, bool isTunnel = false)
    {
        var parts = IPAddress.Parse(address).GetAddressBytes();
        var name = adapter.Split(" [")[0];
        if (SharedVpns.FirstOrDefault(app => app.Matches(adapter, description)) is { } known)
            return new(address, known.Name, AddressReach.Vpn);
        if (IsVpnRange(parts))
            return new(address, name, AddressReach.Vpn);
        if (Mentions(InternetVpns, adapter, description))
            return new(address, name, IsSharedRange(parts) ? AddressReach.Vpn : AddressReach.ThisComputer);
        if (!IsPrivateRange(parts))
            return new(address, name, AddressReach.Internet);
        if (isTunnel || Mentions(OtherVpns, adapter, description) || HasPrefix(adapter, OtherVpnPrefixes))
            return new(address, name, AddressReach.Vpn);
        return new(address, name, hasGateway ? AddressReach.LocalNetwork : AddressReach.ThisComputer);
    }

    public static IReadOnlyList<HostAddress> Arrange(IEnumerable<HostAddress> found)
    {
        var all = found.ToArray();
        var useful = all.Where(address => address.Reach != AddressReach.ThisComputer).ToArray();
        return [.. (useful.Length > 0 ? useful : all).OrderBy(address => address.Reach).ThenBy(VpnOrder)];
    }

    public static string Validate(string? address)
    {
        var value = address?.Trim() ?? "";
        var valid = Uri.CheckHostName(value) switch
        {
            UriHostNameType.IPv4 => IPAddress.TryParse(value, out var parsed) && IsUsable(parsed) && parsed.ToString() == value,
            UriHostNameType.Dns => value.Any(char.IsAsciiLetter) && value.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-')
                && !value.Equals("localhost", StringComparison.OrdinalIgnoreCase),
            _ => false
        };
        return valid ? value : throw new DesktopException(DesktopErrorCode.InvalidHostAddress);
    }

    public static bool IsMissing(string? address)
    {
        if (!IPAddress.TryParse(address?.Trim(), out var parsed) || !IsUsable(parsed))
            return false;
        var parts = parsed.GetAddressBytes();
        return (IsPrivateRange(parts) || IsVpnRange(parts)) && !IsOfThisComputer(parsed.ToString());
    }

    public static string PlayerUrl(string? address) => $"http://{Validate(address)}:{BackendPort}";

    public static string ListenUrl(string? address)
    {
        var host = Validate(address);
        return $"http://{(IsOfThisComputer(host) ? host : "0.0.0.0")}:{BackendPort}";
    }

    private static IReadOnlyList<HostAddress> Detect()
    {
        var found = new List<HostAddress>();
        foreach (var adapter in ActiveAdapters())
        {
            try
            {
                var properties = adapter.GetIPProperties();
                var hasGateway = properties.GatewayAddresses.Any(gateway =>
                    gateway.Address.AddressFamily == AddressFamily.InterNetwork && !gateway.Address.Equals(IPAddress.Any));
                foreach (var address in properties.UnicastAddresses.Select(unicast => unicast.Address).Where(IsUsable))
                    found.Add(Describe(address.ToString(), adapter.Name, adapter.Description, hasGateway,
                        adapter.NetworkInterfaceType is NetworkInterfaceType.Tunnel or NetworkInterfaceType.Ppp));
            }
            catch (NetworkInformationException)
            {
            }
        }
        return Arrange(found);
    }

    private static int VpnOrder(HostAddress address)
    {
        var order = Array.FindIndex(SharedVpns, app => app.Name == address.Adapter);
        return order < 0 ? SharedVpns.Length : order;
    }

    private static bool Mentions(string[] names, string adapter, string description) =>
        names.Any(name => adapter.Contains(name, StringComparison.OrdinalIgnoreCase) || description.Contains(name, StringComparison.OrdinalIgnoreCase));

    private static bool HasPrefix(string adapter, params string[] prefixes) =>
        prefixes.Any(prefix => adapter.StartsWith(prefix, StringComparison.Ordinal) && adapter.Length > prefix.Length
            && !adapter.Contains(' '));

    private static bool IsOfThisComputer(string host)
    {
        if (!IPAddress.TryParse(host, out var wanted))
            return false;
        try
        {
            return ActiveAdapters().Any(adapter => adapter.GetIPProperties().UnicastAddresses.Any(unicast => unicast.Address.Equals(wanted)));
        }
        catch (NetworkInformationException)
        {
            return false;
        }
    }

    private static IEnumerable<NetworkInterface> ActiveAdapters() =>
        NetworkInterface.GetAllNetworkInterfaces().Where(adapter =>
            adapter.OperationalStatus is OperationalStatus.Up or OperationalStatus.Unknown && adapter.NetworkInterfaceType != NetworkInterfaceType.Loopback);

    private static bool IsSharedRange(byte[] parts) => parts[0] == 100 && parts[1] is >= 64 and < 128;

    private static bool IsVpnRange(byte[] parts) => parts[0] is 25 or 26;

    private static bool IsPrivateRange(byte[] parts) =>
        IsSharedRange(parts) || parts[0] == 10 || parts[0] == 172 && parts[1] is >= 16 and < 32 || parts[0] == 192 && parts[1] == 168;

    private static bool IsUsable(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(address))
            return false;
        var parts = address.GetAddressBytes();
        return parts[0] is > 0 and < 224 && !(parts[0] == 169 && parts[1] == 254);
    }

    private sealed record VpnApp(string Name, string[] Keywords, string? Prefix)
    {
        public bool Matches(string adapter, string description) =>
            Mentions(Keywords, adapter, description) || Prefix is not null && HasPrefix(adapter, Prefix);
    }
}
