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
    private static readonly string[] VpnNames =
        ["ZeroTier", "Tailscale", "Radmin", "Hamachi", "WireGuard", "OpenVPN", "NetBird", "Nebula", "TAP-Windows"];
    private static readonly string[] VpnPrefixes = ["zt", "wg", "tailscale", "tun", "tap", "ham", "wt"];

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

    public static AddressReach ReachOf(string address, string adapter, string description, bool hasGateway)
    {
        if (VpnNames.Any(name => adapter.Contains(name, StringComparison.OrdinalIgnoreCase) || description.Contains(name, StringComparison.OrdinalIgnoreCase))
            || !OperatingSystem.IsWindows() && VpnPrefixes.Any(prefix => adapter.StartsWith(prefix, StringComparison.Ordinal)))
            return AddressReach.Vpn;
        var parts = IPAddress.Parse(address).GetAddressBytes();
        var isPrivate = parts[0] == 10 || parts[0] == 172 && parts[1] is >= 16 and < 32 || parts[0] == 192 && parts[1] == 168
            || parts[0] == 100 && parts[1] is >= 64 and < 128;
        if (!isPrivate)
            return AddressReach.Internet;
        return hasGateway ? AddressReach.LocalNetwork : AddressReach.ThisComputer;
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

    public static string PlayerUrl(string? address) => $"http://{Validate(address)}:{BackendPort}";

    public static string ListenUrl(string? address)
    {
        var host = Validate(address);
        return $"http://{(IsOfThisComputer(host) ? host : "0.0.0.0")}:{BackendPort}";
    }

    private static HostAddress[] Detect()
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
                    found.Add(new HostAddress(address.ToString(), adapter.Name.Split(" [")[0], ReachOf(address.ToString(), adapter.Name, adapter.Description, hasGateway)));
            }
            catch (NetworkInformationException)
            {
            }
        }
        var useful = found.Where(address => address.Reach != AddressReach.ThisComputer).ToArray();
        return [.. (useful.Length > 0 ? useful : [.. found]).OrderBy(address => address.Reach).ThenBy(VpnOrder)];
    }

    private static int VpnOrder(HostAddress address)
    {
        var order = Array.FindIndex(VpnNames, name => address.Adapter.Contains(name, StringComparison.OrdinalIgnoreCase));
        return order < 0 ? VpnNames.Length : order;
    }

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

    private static bool IsUsable(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(address))
            return false;
        var parts = address.GetAddressBytes();
        return parts[0] is > 0 and < 224 && !(parts[0] == 169 && parts[1] == 254);
    }
}
