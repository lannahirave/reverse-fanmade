using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using ReVerse.Capture.Configuration;
using ReVerse.Capture.Logging;

namespace Provider.Tests;

internal static class ServerModeTests
{
    public static void Defaults() => InFolder(folder =>
    {
        var off = Configure([]);
        Assert.That(Apply(off, folder, "203.0.113.5") is null && off["Signaling:PublicHost"] is null, "a backend without server mode is unchanged");

        var on = Configure(new() { ["Server:Enabled"] = "true", ["Server:Players"] = "4", ["Server:UdpPort"] = "5075" });
        var notice = Apply(on, folder, "203.0.113.5");
        Assert.That(notice!.Contains("http://203.0.113.5:6080", StringComparison.Ordinal) && notice.Contains("UDP 5075", StringComparison.Ordinal), "the notice shows what players and the firewall need");
        Assert.That(on["urls"] == "http://0.0.0.0:6080" && on["Signaling:PublicHost"] == "203.0.113.5" && on["Signaling:Port"] == "5075"
            && on["Matchmaking:Rulesets:match_master"] == "4" && on["Capture:LogRetentionDays"] == "14", "server mode fills in the settings");
        Assert.That(on["Relay:DatabasePath"] == Path.Combine(folder, "data", "accounts.db"), "accounts are kept in the data folder");

        const string variable = "Signaling__Port";
        Environment.SetEnvironmentVariable(variable, "5999");
        try
        {
            var overridden = Configure(new() { ["Server:Enabled"] = "true", ["Server:PublicHost"] = "play.example.org" });
            Apply(overridden, folder, null);
            Assert.That(overridden["Signaling:Port"] == "5999" && overridden["Signaling:PublicHost"] == "play.example.org", "environment variables win and a given host is not looked up");
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, null);
        }
    });

    public static void Key() => InFolder(folder =>
    {
        Dictionary<string, string?> server = new() { ["Server:Enabled"] = "true", ["Server:PublicHost"] = "203.0.113.5" };
        var first = Configure(server);
        var notice = Apply(first, folder, null);
        var key = first["Access:ApiKey"]!;
        Assert.That(key.Length == 32 && notice!.Contains(key, StringComparison.Ordinal), "the first start creates a key and shows it");
        var second = Configure(server);
        Apply(second, folder, null);
        Assert.That(second["Access:ApiKey"] == key, "the key survives a restart");
        var chosen = Configure(new(server) { ["Access:ApiKey"] = "a-key-chosen-by-the-host" });
        Apply(chosen, folder, null);
        Assert.That(chosen["Access:ApiKey"] == "a-key-chosen-by-the-host", "a chosen key is kept");
        var open = Configure(new(server) { ["Server:Open"] = "true" });
        Assert.That(Apply(open, folder, null)!.Contains("(none)", StringComparison.Ordinal) && string.IsNullOrEmpty(open["Access:ApiKey"]), "an open server has no key");
    });

    public static void Problems() => InFolder(folder =>
    {
        Fails(new() { ["Server:Enabled"] = "true" }, "Server:PublicHost");
        Fails(new() { ["Server:Enabled"] = "true", ["Server:Players"] = "11" }, "Server:Players");
        Fails(new() { ["Server:Enabled"] = "true", ["Server:HttpPort"] = "0" }, "ports");
        File.WriteAllText(Path.Combine(folder, "taken"), "");
        Fails(new() { ["Server:Enabled"] = "true", ["Server:PublicHost"] = "203.0.113.5", ["Server:DataDirectory"] = "taken" }, "cannot be written");
        var accounts = Path.Combine(Directory.CreateDirectory(Path.Combine(folder, "locked")).FullName, "accounts.db");
        File.WriteAllText(accounts, "");
        File.SetAttributes(accounts, FileAttributes.ReadOnly);
        try
        {
            if (!Environment.IsPrivilegedProcess || OperatingSystem.IsWindows())
                Fails(new() { ["Server:Enabled"] = "true", ["Server:PublicHost"] = "203.0.113.5", ["Server:DataDirectory"] = "locked" }, "cannot be written");
        }
        finally
        {
            File.SetAttributes(accounts, FileAttributes.Normal);
        }

        void Fails(Dictionary<string, string?> settings, string expected)
        {
            try
            {
                Apply(Configure(settings), folder, null);
            }
            catch (ArgumentException exception) when (exception.Message.Contains(expected, StringComparison.Ordinal))
            {
                return;
            }
            throw new InvalidOperationException($"no error about {expected}");
        }
    });

    public static void Cleanup() => InFolder(folder =>
    {
        var now = DateTime.UtcNow;
        foreach (var (name, days) in new[] { ("old.jsonl", 20), ("old.log", 20), ("old.txt", 20), ("new.jsonl", 2), ("old.db", 20) })
        {
            File.WriteAllText(Path.Combine(folder, name), name);
            File.SetLastWriteTimeUtc(Path.Combine(folder, name), now.AddDays(-days));
        }
        var cleanup = new LogCleanup(new CaptureOptions(), null!, NullLogger<LogCleanup>.Instance);
        cleanup.Clean(folder, now.AddDays(-14));
        cleanup.Clean(Path.Combine(folder, "missing"), now);
        var left = Directory.GetFiles(folder).Select(Path.GetFileName).Order().ToArray();
        Assert.That(left is ["new.jsonl", "old.db"], $"only old log files are deleted, left: {string.Join(' ', left)}");
    });

    private static ConfigurationManager Configure(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationManager();
        configuration.AddInMemoryCollection(settings);
        configuration.AddEnvironmentVariables();
        return configuration;
    }

    private static string? Apply(ConfigurationManager configuration, string folder, string? detected) =>
        ServerMode.ApplyAsync(configuration, folder, () => Task.FromResult(detected)).GetAwaiter().GetResult();

    private static void InFolder(Action<string> run)
    {
        var folder = Directory.CreateTempSubdirectory("reverse-server-mode-").FullName;
        try
        {
            run(folder);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
