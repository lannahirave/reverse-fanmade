using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace ReVerse.Relay.Desktop;

public static class BackendCommand
{
    public static string EntryName => OperatingSystem.IsWindows() ? "ReVerse.Capture.exe" : "ReVerse.Capture";

    public const int MinPlayers = 2;
    public const int MaxPlayers = 50;
    public const int MaxFillWaitSeconds = 100;

    public static string Build(string backendFolder, string address, int players, bool udpLoggingAllowed = false, int fillWaitSeconds = 0,
        string serverApiKey = "")
    {
        var folder = Path.GetFullPath(backendFolder.Trim().Trim('"'));
        var host = HostAddress.Validate(address);
        var apiKey = ValidateApiKey(serverApiKey);
        if (players is < MinPlayers or > MaxPlayers)
            throw new DesktopArgumentOutOfRangeException(DesktopErrorCode.InvalidPlayerCount, nameof(players));
        if (fillWaitSeconds is < 0 or > MaxFillWaitSeconds)
            throw new DesktopArgumentOutOfRangeException(DesktopErrorCode.InvalidFillWait, nameof(fillWaitSeconds));
        var settings = new[]
        {
            "Relay__Enabled=true",
            "Steam__Mode=fallback",
            "Matchmaking__ExperimentalSessionProtocol=true",
            $"Matchmaking__Rulesets__match_master={players}",
            $"Matchmaking__PartialMatchWaitSeconds={fillWaitSeconds}",
            "Matchmaking__IgnorePlayerAttributes=true",
            $"ASPNETCORE_URLS={HostAddress.ListenUrl(host)}",
            "Signaling__Enabled=true",
            $"UdpLogging__Enabled={udpLoggingAllowed.ToString().ToLowerInvariant()}",
            "Signaling__PeerDiagnostics=true",
            "Signaling__BindAddress=0.0.0.0",
            $"Signaling__PublicHost={host}",
            "Signaling__Port=5070",
            "Signaling__PublicPort=5070",
            "Signaling__ExperimentalReplies=true",
            "Signaling__Reply19=1",
            "Signaling__Reply21=1",
            "Signaling__RegistrationFieldBIsPeerNumber=true"
        };
        if (apiKey.Length > 0)
            settings = [.. settings, $"Access__ApiKey={apiKey}"];
        var controlSetting = $"Capture__DetailedLogsControlFile={RelaySettings.DetailedLogsControlFile}";
        return OperatingSystem.IsWindows()
            ? string.Join(" && ", settings.Append(controlSetting).Select(setting => $"set \"{setting}\"")) +
              $" && \"{Path.Combine(folder, EntryName)}\""
            : string.Join(' ',
            [
                "env",
                .. settings,
                $"'{controlSetting.Replace("'", "'\\''", StringComparison.Ordinal)}'",
                $"./{EntryName}"
            ]);
    }

    public static string GetEntryPath(string backendFolder) =>
        Path.Combine(Path.GetFullPath(backendFolder.Trim().Trim('"')), EntryName);

    public static string GenerateApiKey() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();

    public static string ValidateApiKey(string? apiKey)
    {
        var value = apiKey?.Trim() ?? "";
        if (!RelaySettings.IsValidServerApiKey(value))
            throw new DesktopException(DesktopErrorCode.InvalidServerApiKey);
        return value;
    }
}

internal sealed class BackendHostController : IAsyncDisposable
{
    private readonly object gate = new();
    private Process? process;

    public event Action<bool>? RunningChanged;

    public bool IsRunning
    {
        get
        {
            lock (gate)
                return process is { HasExited: false };
        }
    }

    public void Start(string backendFolder, string command)
    {
        var folder = Path.GetFullPath(backendFolder.Trim().Trim('"'));
        var launcher = BackendCommand.GetEntryPath(folder);
        if (!Directory.Exists(folder))
            throw new DesktopException(DesktopErrorCode.BackendFolderDoesNotExist);
        if (!File.Exists(launcher))
            throw new DesktopException(DesktopErrorCode.BackendExecutableMissing, entryName: BackendCommand.EntryName);
        command = command.Trim();
        if (command.Length == 0)
            throw new DesktopException(DesktopErrorCode.BackendCommandRequired);
        if (OperatingSystem.IsLinux())
            EnsureExecutable(launcher);
        lock (gate)
        {
            if (process is { HasExited: false })
                throw new DesktopException(DesktopErrorCode.BackendAlreadyRunning);
            process?.Dispose();
            process = Process.Start(CreateStartInfo(folder, command)) ??
                throw new DesktopException(DesktopErrorCode.BackendProcessCouldNotStart);
            process.EnableRaisingEvents = true;
            process.Exited += OnExited;
        }
        RunningChanged?.Invoke(true);
    }

    private static ProcessStartInfo CreateStartInfo(string folder, string command)
    {
        if (OperatingSystem.IsWindows())
        {
            var commandInterpreter = Environment.GetEnvironmentVariable("ComSpec");
            if (string.IsNullOrWhiteSpace(commandInterpreter))
                commandInterpreter = Path.Combine(Environment.SystemDirectory, "cmd.exe");
            return new ProcessStartInfo
            {
                FileName = commandInterpreter,
                Arguments = $"/k \"{command}\"",
                WorkingDirectory = folder,
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Normal
            };
        }

        var shell = Environment.GetEnvironmentVariable("SHELL");
        if (string.IsNullOrWhiteSpace(shell) || !Path.IsPathRooted(shell) || !File.Exists(shell))
            shell = "/bin/sh";
        var startInfo = new ProcessStartInfo
        {
            FileName = shell,
            WorkingDirectory = folder,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add("-c");
        startInfo.ArgumentList.Add(command);
        return startInfo;
    }

    [SupportedOSPlatform("linux")]
    private static void EnsureExecutable(string path)
    {
        try
        {
            var mode = File.GetUnixFileMode(path);
            if ((mode & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) == 0)
                File.SetUnixFileMode(path, mode | UnixFileMode.UserExecute);
        }
        catch (IOException exception)
        {
            throw new DesktopException(DesktopErrorCode.BackendExecutablePermission, innerException: exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new DesktopException(DesktopErrorCode.BackendExecutablePermission, innerException: exception);
        }
    }

    public async Task StopAsync()
    {
        Process? old;
        lock (gate)
        {
            old = process;
            process = null;
            if (old is not null)
                old.Exited -= OnExited;
        }
        if (old is null)
            return;
        try
        {
            if (!old.HasExited)
            {
                old.Kill(true);
                await old.WaitForExitAsync();
            }
        }
        finally
        {
            old.Dispose();
            RunningChanged?.Invoke(false);
        }
    }

    private void OnExited(object? sender, EventArgs e)
    {
        lock (gate)
        {
            if (!ReferenceEquals(process, sender))
                return;
            process?.Dispose();
            process = null;
        }
        RunningChanged?.Invoke(false);
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
    }
}
