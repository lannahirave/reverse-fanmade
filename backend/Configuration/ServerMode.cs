using System.Security.Cryptography;
using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.Configuration.Memory;
using ReVerse.Capture.Matchmaking;
using Serilog;

namespace ReVerse.Capture.Configuration;

public sealed class ServerOptions
{
    public bool Enabled { get; set; }
    public string PublicHost { get; set; } = "";
    public int Players { get; set; } = 6;
    public int FillWaitSeconds { get; set; } = 15;
    public int HttpPort { get; set; } = 6080;
    public int UdpPort { get; set; } = 5070;
    public string DataDirectory { get; set; } = "data";
    public bool Open { get; set; }

    public void Validate()
    {
        if (Players is < MatchSize.Minimum or > MatchSize.Maximum) throw new ArgumentException($"Server:Players must be between {MatchSize.Minimum} and {MatchSize.Maximum}.");
        if (FillWaitSeconds is < 0 or > 100) throw new ArgumentException("Server:FillWaitSeconds must be between 0 and 100.");
        if (HttpPort is < 1 or > 65535 || UdpPort is < 1 or > 65535) throw new ArgumentException("Server ports must be between 1 and 65535.");
        if (string.IsNullOrWhiteSpace(DataDirectory)) throw new ArgumentException("Server:DataDirectory cannot be blank.");
    }
}

public static class ServerMode
{
    public static async Task<string?> ApplyAsync(ConfigurationManager configuration, string contentRoot, Func<Task<string?>> detectPublicHost)
    {
        var options = configuration.GetSection("Server").Get<ServerOptions>() ?? new ServerOptions();
        if (!options.Enabled)
            return null;
        options.Validate();

        var data = Path.GetFullPath(options.DataDirectory, contentRoot);
        RequireWritable(data);
        var publicHost = options.PublicHost.Trim();
        if (publicHost.Length == 0)
            publicHost = configuration["Signaling:PublicHost"] is { Length: > 0 } configured ? configured : await detectPublicHost() ?? "";
        if (publicHost.Length == 0)
            throw new ArgumentException("The public address of this server could not be found. Set Server:PublicHost to its public IP address or host name.");

        var defaults = new Dictionary<string, string?>
        {
            ["Relay:Enabled"] = "true",
            ["Relay:DatabasePath"] = Path.Combine(data, "accounts.db"),
            ["Capture:LogDirectory"] = Path.Combine(data, "logs"),
            ["Capture:LogRetentionDays"] = "14",
            ["Steam:Mode"] = "fallback",
            ["Matchmaking:ExperimentalSessionProtocol"] = "true",
            ["Matchmaking:Rulesets:match_master"] = $"{options.Players}",
            ["Matchmaking:PartialMatchWaitSeconds"] = $"{options.FillWaitSeconds}",
            ["Matchmaking:IgnorePlayerAttributes"] = "true",
            ["Signaling:Enabled"] = "true",
            ["Signaling:PeerDiagnostics"] = "true",
            ["Signaling:BindAddress"] = "0.0.0.0",
            ["Signaling:PublicHost"] = publicHost,
            ["Signaling:Port"] = $"{options.UdpPort}",
            ["Signaling:PublicPort"] = $"{options.UdpPort}",
            ["Signaling:ExperimentalReplies"] = "true",
            ["Signaling:Reply19"] = "1",
            ["Signaling:Reply21"] = "1",
            ["Signaling:RegistrationFieldBIsPeerNumber"] = "true"
        };
        if (string.IsNullOrWhiteSpace(configuration["urls"]))
            defaults["urls"] = $"http://0.0.0.0:{options.HttpPort}";
        AddDefaults(configuration, defaults);
        if (!options.Open && string.IsNullOrWhiteSpace(configuration["Access:ApiKey"]))
            configuration.AddInMemoryCollection([new("Access:ApiKey", SavedKey(Path.Combine(data, "api-key.txt")))]);

        var key = configuration["Access:ApiKey"];
        return $"""

            ==============================================================
             Players enter these values in the relay app:
               Backend server : http://{publicHost}:{options.HttpPort}
               Server API key : {(string.IsNullOrWhiteSpace(key) ? "(none)" : key)}

             Open these ports to the internet: TCP {options.HttpPort} and UDP {options.UdpPort}
             Players per match: {options.Players}   Fill wait: {options.FillWaitSeconds} s
            ==============================================================

            """;
    }

    public static async Task<string?> DetectPublicHostAsync()
    {
        using var client = new HttpClient();
        foreach (var address in new[] { "https://checkip.amazonaws.com", "https://api.ipify.org" })
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                var answer = (await client.GetStringAsync(address, timeout.Token)).Trim();
                if (System.Net.IPAddress.TryParse(answer, out var found) && found.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                    return answer;
            }
            catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
            {
                Log.Warning(exception, "Public address lookup failed: {Address}", address);
            }
        }
        return null;
    }

    public static async Task<bool> IsHealthyAsync(int port)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
        try
        {
            using var answer = await client.GetAsync($"http://127.0.0.1:{port}/relay/account/login");
            return (int)answer.StatusCode < 500;
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
        {
            return false;
        }
    }

    private static void AddDefaults(ConfigurationManager configuration, Dictionary<string, string?> defaults)
    {
        IList<IConfigurationSource> sources = configuration.Sources;
        var index = sources.Count;
        while (index > 0 && sources[index - 1] is not EnvironmentVariablesConfigurationSource { Prefix: null or "" })
            index--;
        sources.Insert(Math.Max(index - 1, 0), new MemoryConfigurationSource { InitialData = defaults });
    }

    private static void RequireWritable(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            var probe = Path.Combine(directory, $"write-test-{Guid.NewGuid():N}");
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
            {
            }
            var accounts = Path.Combine(directory, "accounts.db");
            if (File.Exists(accounts))
                using (new FileStream(accounts, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
                {
                }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new ArgumentException($"The data folder {directory} cannot be written. {exception.Message}", exception);
        }
    }

    private static string SavedKey(string path)
    {
        if (File.Exists(path) && File.ReadAllText(path).Trim() is { Length: > 0 } saved)
            return saved;
        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        File.WriteAllText(path, key + "\n");
        return key;
    }
}
