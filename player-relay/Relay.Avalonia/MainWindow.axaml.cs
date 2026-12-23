using System.Diagnostics;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using ReVerse.Relay;

namespace ReVerse.Relay.Desktop;

public sealed partial class MainWindow : Window
{
    private const string LaunchOptions = "/Rebe/HjmUriStr:http://127.0.0.1:5080";
    private const string SteamAppId = "1236300";
    private const string GameLaunchUri = "steam://rungameid/" + SteamAppId;
    private const string DiscordBaseUrl = "https://discord.gg/";
    private const string DiscordInviteCode = "9quUXs5PyQ";
    private const string DiscordUrl = DiscordBaseUrl + DiscordInviteCode;
    private const string GuideUrl = "https://steamcommunity.com/sharedfiles/filedetails/?id=3800233626";
    private const int RelayHttpPort = 5080;
    private const int RelayHttpsPort = 5081;
    private static readonly TimeSpan BotLeaveLimit = TimeSpan.FromSeconds(8);
    private static bool SupportsBackendHosting => OperatingSystem.IsWindows() || OperatingSystem.IsLinux();
    private static readonly IBrush StoppedBrush = new SolidColorBrush(Color.Parse("#5E5751"));
    private static readonly IBrush WorkingBrush = new SolidColorBrush(Color.Parse("#C98F43"));
    private static readonly IBrush RunningBrush = new SolidColorBrush(Color.Parse("#94A978"));
    private static readonly IBrush ErrorBrush = new SolidColorBrush(Color.Parse("#C7212B"));
    private readonly BackendHostController backendHost = new();
    private readonly ILocalizationService localization = new TranslationService();
    private RelaySettings settings = new();
    private RelayService? service;
    private HostAddress? selectedAddress;
    private string? automaticAddress;
    private Exception? currentError;
    private IReadOnlyList<PortOwner> portOwners = [];
    private Exception? addressError;
    private Exception? backendStatusError;
    private RelayStatus relayStatus = RelayStatus.Stopped;
    private AddressStatus addressStatus;
    private BackendStatus backendStatus;
    private bool busy;
    private bool addressDetectionStarted;
    private bool launchOptionsCopied;
    private bool backendUrlCopied;
    private bool apiKeyCopied;

    public MainWindow()
    {
        InitializeComponent();
        LanguageSelector.LanguagePicked += OnLanguagePicked;
        localization.LanguageChanged += OnLanguageChanged;
        LaunchOptionsEntry.Text = LaunchOptions;
        PlayersEntry.Minimum = BackendCommand.MinPlayers;
        PlayersEntry.Maximum = BackendCommand.MaxPlayers;
        PlayersEntry.Value = BackendCommand.MinPlayers;
        FillWaitEntry.Value = 15;
        Closed += (_, _) => StopForShutdown();
        LoadSettings();
        HostTab.IsVisible = SupportsBackendHosting;
        BackendFooter.IsVisible = SupportsBackendHosting;
        MainTabs.SelectionChanged += OnTabChanged;
        Bots.Changed += (_, _) => RenderFooter();
        Bots.DescribeError = GetErrorText;
        Bots.ConnectRequested += async (_, _) => await ConnectBotsAsync();
        if (SupportsBackendHosting)
            backendHost.RunningChanged += OnBackendRunningChanged;
        ApplyLanguage();
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        ApplyLanguage();
    }

    private void OnLanguagePicked(Language language)
    {
        localization.SetLanguage(language.Code);
        settings.LanguageCode = language.Code;
        try
        {
            settings.Save();
        }
        catch (Exception exception)
        {
            ShowError(exception);
        }
    }

    private void ApplyLanguage()
    {
        var text = localization.Current;
        FlowDirection = localization.Language.RightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        Classes.Set("no-capitals", !localization.Language.HasCapitals);
        LanguageSelector.ApplyLanguage(localization.Language, text);
        ToolTip.SetTip(DiscordButton, text.DiscordTooltip);
        PlayTab.Header = text.PlayTab;
        HostTab.Header = text.HostTab;
        BotsTab.Header = text.BotsTab;
        Bots.ApplyLanguage(text);

        PlayerRelayTitleText.Text = text.PlayerRelayTitle;
        PlayerRelayDescriptionText.Text = text.PlayerRelayDescription;
        UsernameLabelText.Text = text.UsernameLabel;
        UsernameEntry.PlaceholderText = text.UsernamePlaceholder;
        BackendServerLabelText.Text = text.BackendServerLabel;
        ToolTip.SetTip(BackendServerHelp, text.BackendServerTooltip);
        ServerApiKeyLabelText.Text = text.ServerApiKeyLabel;
        ServerApiKeyEntry.PlaceholderText = text.ServerApiKeyPlaceholder;
        ToolTip.SetTip(ServerApiKeyHelp, text.ServerApiKeyTooltip);
        SteamLaunchOptionLabelText.Text = text.SteamLaunchOptionLabel;
        ToolTip.SetTip(SteamLaunchOptionHelp, text.SteamLaunchOptionTooltip);
        ToolTip.SetTip(CopyButton, text.CopyLaunchOptionTooltip);
        CopyButton.Content = launchOptionsCopied ? text.CopiedButton : text.CopyButton;
        ToggleButton.Content = service is null ? text.StartRelayButton : text.StopRelayButton;
        ToolTip.SetTip(ToggleButton, service is null ? text.StartRelayTooltip : text.StopRelayTooltip);
        StartGameText.Text = text.StartGameButton;
        ToolTip.SetTip(StartGameButton, text.StartGameTooltip);
        OpenGameFolderButton.Content = text.OpenGameFolderButton;
        ToolTip.SetTip(OpenGameFolderButton, text.OpenGameFolderTooltip);
        RenderDetailedLogs();
        RelayPortsText.Text = text.RelayPorts;
        PleaseWaitText.Text = text.PleaseWait;

        BackendHostTitleText.Text = text.BackendHostTitle;
        BackendHostDescriptionText.Text = text.BackendHostDescription;
        BackendFolderLabelText.Text = text.BackendFolderLabel;
        HostFolderEntry.PlaceholderText = text.BackendFolderPlaceholder;
        ToolTip.SetTip(BackendFolderHelp, text.BackendFolderTooltip);
        BrowseBackendButton.Content = text.BrowseButton;
        GuideButton.Content = text.GuideButton;
        ToolTip.SetTip(GuideButton, text.GuideTooltip);
        ToolTip.SetTip(BrowseBackendButton, text.BrowseBackendTooltip);
        HostAddressLabelText.Text = text.HostAddressLabel;
        ToolTip.SetTip(HostAddressHelp, text.HostAddressTooltip);
        DetectAddressButton.Content = text.DetectButton;
        ToolTip.SetTip(DetectAddressButton, text.DetectAddressTooltip);
        PlayersLabelText.Text = text.PlayersLabel;
        ToolTip.SetTip(PlayersHelp, text.PlayersTooltip);
        FillWaitLabelText.Text = text.FillWaitLabel;
        ToolTip.SetTip(FillWaitHelp, text.FillWaitTooltip);
        HostApiKeyLabelText.Text = text.ServerApiKeyLabel;
        HostApiKeyEntry.PlaceholderText = text.HostApiKeyPlaceholder;
        ToolTip.SetTip(HostApiKeyHelp, text.HostApiKeyTooltip);
        GenerateApiKeyButton.Content = text.GenerateButton;
        ToolTip.SetTip(GenerateApiKeyButton, text.GenerateApiKeyTooltip);
        CopyApiKeyButton.Content = apiKeyCopied ? text.CopiedButton : text.CopyButton;
        ToolTip.SetTip(CopyApiKeyButton, text.CopyApiKeyTooltip);
        PlayerConnectionUrlLabelText.Text = text.PlayerConnectionUrlLabel;
        PlayerBackendUrlEntry.PlaceholderText = text.PlayerConnectionUrlPlaceholder;
        CopyBackendUrlButton.Content = backendUrlCopied ? text.CopiedButton : text.CopyButton;
        ToolTip.SetTip(CopyBackendUrlButton, text.CopyPlayerUrlTooltip);
        PlayerConnectionUrlDescriptionText.Text = text.PlayerConnectionUrlDescription;
        AdvancedCommandExpander.Header = text.AdvancedCommandHeader;
        StartBackendButton.Content = text.StartBackendButton;
        ToolTip.SetTip(StartBackendButton, text.StartBackendTooltip);
        StopBackendButton.Content = text.StopBackendButton;
        ToolTip.SetTip(StopBackendButton, text.StopBackendTooltip);
        RenderUdpLogging();
        UdpLoggingDescriptionText.Text = text.UdpLoggingDescription;

        SetStatus(relayStatus);
        RenderAddressStatus();
        RenderBackendStatus();
        UpdateBackendFolderStatus(HostFolderEntry.Text?.Trim() ?? "");

        if (currentError is not null)
            RenderError();
    }

    private async Task ConnectBotsAsync()
    {
        if (Bots.Host is not null || Bots.Availability == BotAvailability.Connecting)
            return;
        if (!File.Exists(ProcessBotHost.ProgramPath))
        {
            Bots.Availability = BotAvailability.Missing;
            return;
        }
        Bots.Availability = BotAvailability.Connecting;
        try
        {
            var host = await ProcessBotHost.StartAsync(ProcessBotHost.ProgramPath, BotServer);
            Bots.Host = host;
            Bots.Availability = BotAvailability.Connected;
            host.Exited += () => Dispatcher.UIThread.Post(() => OnBotsExited(host));
            if (host.HasEnded)
                OnBotsExited(host);
        }
        catch (Exception)
        {
            Bots.Availability = BotAvailability.Incompatible;
        }
    }

    private async void OnBotsExited(IBotHost host)
    {
        if (!ReferenceEquals(Bots.Host, host))
            return;
        Bots.Host = null;
        Bots.Availability = BotAvailability.Stopped;
        await host.DisposeAsync();
    }

    private (Uri Server, string ApiKey) BotServer()
    {
        var connection = new RelaySettings
        {
            Username = "bots",
            BackendAddress = BackendEntry.Text ?? "",
            ServerApiKey = ServerApiKeyEntry.Text ?? ""
        };
        return (connection.Validate(), connection.ServerApiKey);
    }

    private static string GetBackendEntryName() => BackendCommand.EntryName;

    private async void OnTabChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.Source, MainTabs))
            return;
        if (BotsTab.IsSelected)
            await ConnectBotsAsync();
        if (!HostTab.IsSelected || addressDetectionStarted)
            return;
        addressDetectionStarted = true;
        var addresses = await DetectAddressesAsync();
        if (addresses.Count > 0 && string.IsNullOrWhiteSpace(HostAddressEntry.Text) && !backendHost.IsRunning)
            SelectAddress(addresses[0]);
    }

    private void OnGuideClicked(object? sender, RoutedEventArgs e) => OpenLink(GuideUrl);

    private void OnDiscordClicked(object? sender, RoutedEventArgs e) => OpenLink(DiscordUrl);

    private async void OpenLink(string url)
    {
        try
        {
            var launcher = GetTopLevel(this)?.Launcher;
            if (launcher is not null)
                await launcher.LaunchUriAsync(new Uri(url));
        }
        catch (Exception exception)
        {
            ShowError(exception);
        }
    }

    private void LoadSettings()
    {
        try
        {
            settings = RelaySettings.Load();
            localization.SetLanguage(settings.LanguageCode);
            UsernameEntry.Text = settings.Username;
            BackendEntry.Text = settings.BackendAddress;
            HostFolderEntry.Text = settings.BackendFolder;
            HostAddressEntry.Text = settings.HostAddress;
            PlayersEntry.Value = Math.Clamp(settings.BackendPlayers, BackendCommand.MinPlayers, BackendCommand.MaxPlayers);
            FillWaitEntry.Value = Math.Clamp(settings.BackendFillWaitSeconds, 0, BackendCommand.MaxFillWaitSeconds);
        }
        catch (Exception exception)
        {
            ShowError(exception);
            ToggleButton.IsEnabled = false;
            SetStatus(RelayStatus.SettingsLoadFailed);
        }
    }

    private async void OnToggleClicked(object? sender, RoutedEventArgs e)
    {
        await ToggleAsync();
    }

    private void OnDetailedLogsClicked(object? sender, RoutedEventArgs e)
    {
        var previous = settings.DetailedLogsEnabled;
        try
        {
            var enabled = !previous;
            SetDetailedLogsMarker(enabled);
            settings.DetailedLogsEnabled = enabled;
            settings.Save();
            if (service is not null) service.DetailedLogsEnabled = enabled;
            RenderDetailedLogs();
            HideError();
        }
        catch (Exception exception)
        {
            settings.DetailedLogsEnabled = previous;
            try { SetDetailedLogsMarker(previous); } catch { }
            ShowError(exception);
        }
    }

    private async void OnOpenGameFolderClicked(object? sender, RoutedEventArgs e)
    {
        OpenGameFolderButton.IsEnabled = false;
        try
        {
            var configured = settings.GameDirectory;
            var folder = await Task.Run(() => GameFolder.Find(configured, SteamRoots()));
            if (folder is null)
            {
                ShowError(new DesktopException(DesktopErrorCode.GameFolderNotFound));
                return;
            }
            Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true })?.Dispose();
            HideError();
        }
        catch (Exception exception)
        {
            ShowError(exception);
        }
        finally
        {
            OpenGameFolderButton.IsEnabled = true;
        }
    }

    private static IEnumerable<string> SteamRoots()
    {
        if (OperatingSystem.IsWindows())
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            if (key?.GetValue("SteamPath") is string steamPath && !string.IsNullOrWhiteSpace(steamPath))
                yield return steamPath.Replace('/', Path.DirectorySeparatorChar);
            if (key?.GetValue("SteamExe") is string steamExe && Path.GetDirectoryName(steamExe) is { Length: > 0 } exeDir)
                yield return exeDir.Replace('/', Path.DirectorySeparatorChar);
            var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            if (!string.IsNullOrEmpty(programFilesX86)) yield return Path.Combine(programFilesX86, "Steam");
            yield break;
        }
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        yield return Path.Combine(home, ".steam", "steam");
        yield return Path.Combine(home, ".local", "share", "Steam");
        yield return Path.Combine(home, ".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam");
    }

    private void OnUdpLoggingClicked(object? sender, RoutedEventArgs e)
    {
        var previous = settings.BackendUdpLoggingAllowed;
        try
        {
            if (backendHost.IsRunning) return;
            settings.BackendUdpLoggingAllowed = !previous;
            settings.Save();
            UpdateHostCommand();
        }
        catch (Exception exception)
        {
            settings.BackendUdpLoggingAllowed = previous;
            SetBackendStatus(BackendStatus.Error, exception);
        }
        finally
        {
            RenderUdpLogging();
        }
    }

    private void RenderUdpLogging()
    {
        var text = localization.Current;
        UdpLoggingButton.Content = settings.BackendUdpLoggingAllowed ? text.UdpLoggingOnButton : text.UdpLoggingOffButton;
    }

    private void RenderDetailedLogs()
    {
        var text = localization.Current;
        DetailedLogsButton.Content = settings.DetailedLogsEnabled ? text.DetailedLogsOnButton : text.DetailedLogsOffButton;
        DetailedLogsDescriptionText.Text = text.DetailedLogsDescription;
        DetailedLogsPathText.IsVisible = settings.DetailedLogsEnabled;
        var paths = $"{text.DetailedLogsPathLabel}: {RelaySettings.DetailedLogsDirectory}";
        var folder = HostFolderEntry.Text?.Trim().Trim('"');
        if (!string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder))
            paths += $"\n{text.BackendHostTitle}: {Path.Combine(Path.GetFullPath(folder), "logs")}";
        DetailedLogsPathText.Text = paths;
    }

    private static void SetDetailedLogsMarker(bool enabled)
    {
        var marker = RelaySettings.DetailedLogsControlFile;
        if (enabled)
        {
            Directory.CreateDirectory(RelaySettings.DataDirectory);
            File.WriteAllText(marker, DateTimeOffset.UtcNow.ToString("O"));
        }
        else if (File.Exists(marker)) File.Delete(marker);
    }

    private async void OnBackendKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && service is null)
            await ToggleAsync();
    }

    private async Task ToggleAsync()
    {
        if (busy)
            return;
        busy = true;
        ToggleButton.IsEnabled = false;
        StartGameButton.IsEnabled = false;
        BusyOverlay.IsVisible = true;
        HideError();
        try
        {
            if (service is not null)
            {
                await StopAsync();
                return;
            }

            settings.Username = UsernameEntry.Text ?? "";
            settings.BackendAddress = BackendEntry.Text ?? "";
            settings.ServerApiKey = ServerApiKeyEntry.Text ?? "";
            settings.Validate();
            settings.Save();
            SetInputsEnabled(false);
            SetStatus(RelayStatus.SigningIn);

            var current = new RelayService();
            current.DetailedLogsEnabled = settings.DetailedLogsEnabled;
            service = current;
            current.StatusChanged += status => Dispatcher.UIThread.Post(() =>
            {
                if (ReferenceEquals(service, current))
                    SetStatus(status);
            });
            current.DetailedLogError += exception => Dispatcher.UIThread.Post(() =>
            {
                if (ReferenceEquals(service, current)) ShowError(exception);
            });
            await current.StartAsync(settings);
            ToggleButton.Content = localization.Current.StopRelayButton;
        }
        catch (Exception exception)
        {
            var owners = FindRelayPortOwners();
            await StopAsync();
            SetStatus(RelayStatus.StartFailed);
            ShowError(exception, appendRelayStartAdvice: exception is not RelayException { Code: RelayErrorCode.ServerUnreachable }, owners);
        }
        finally
        {
            busy = false;
            BusyOverlay.IsVisible = false;
            ToggleButton.IsEnabled = true;
            StartGameButton.IsEnabled = service is not null;
        }
    }

    private async void OnStartGameClicked(object? sender, RoutedEventArgs e)
    {
        if (busy || service is null)
            return;
        try
        {
            await Task.Run(StartGame);
        }
        catch (DesktopException exception)
        {
            ShowError(exception);
        }
        catch (Exception exception)
        {
            ShowError(new DesktopException(DesktopErrorCode.GameCouldNotStart, innerException: exception));
        }
    }

    private static void StartGame()
    {
        var steamExe = FindSteamExecutable();
        var startInfo = steamExe is null
            ? new ProcessStartInfo(GameLaunchUri) { UseShellExecute = true }
            : new ProcessStartInfo(steamExe) { ArgumentList = { "-applaunch", SteamAppId, LaunchOptions }, UseShellExecute = false };
        Process.Start(startInfo)?.Dispose();
    }

    private static string? FindSteamExecutable()
    {
        if (!OperatingSystem.IsWindows())
            return null;
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
        var path = key?.GetValue("SteamExe") as string;
        return !string.IsNullOrWhiteSpace(path) && File.Exists(path) ? Path.GetFullPath(path) : null;
    }

    private async Task StopAsync()
    {
        var old = service;
        service = null;
        if (old is not null)
            await old.DisposeAsync();
        SetInputsEnabled(true);
        ToggleButton.Content = localization.Current.StartRelayButton;
        SetStatus(RelayStatus.Stopped);
    }

    private void SetInputsEnabled(bool enabled)
    {
        UsernameEntry.IsEnabled = enabled;
        BackendEntry.IsEnabled = enabled;
        ServerApiKeyEntry.IsEnabled = enabled;
    }

    private void SetStatus(RelayStatus status)
    {
        relayStatus = status;
        StatusText.Text = localization.Current.GetRelayStatusText(status);
        StatusDot.Background = StatusBrush(status);
        RenderFooter();
    }

    private void RenderFooter()
    {
        var text = localization.Current;
        RelayFooterDot.Background = StatusBrush(relayStatus);
        RelayFooterText.Text = $"{text.FooterRelay}: {RelayStateText(text)}";
        ToolTip.SetTip(RelayFooterText, text.GetRelayStatusText(relayStatus));

        (BackendFooterDot.Background, var backendState) = backendStatus switch
        {
            BackendStatus.Running => (RunningBrush, text.StateOn),
            BackendStatus.Stopping => (WorkingBrush, text.StateWorking),
            BackendStatus.Error => (ErrorBrush, text.StateError),
            _ => (StoppedBrush, text.StateOff)
        };
        BackendFooterText.Text = $"{text.FooterBackend}: {backendState}";
        ToolTip.SetTip(BackendFooterText, BackendHostStatusText.Text);

        var bots = Bots.Statuses;
        var active = bots.Count(bot => bot.Active);
        var joined = bots.Count(bot => bot.State == BotState.InLobby || bot.InMatch);
        var failed = bots.Any(bot => bot.State == BotState.Failed);
        BotsFooterDot.Background = failed ? ErrorBrush
            : active == 0 ? StoppedBrush
            : joined < active ? WorkingBrush : RunningBrush;
        BotsFooterText.Text = $"{text.FooterBots}: {(active > 0 ? $"{joined}/{active}" : failed ? text.StateError : text.StateOff)}";
    }

    private string RelayStateText(Translation text) => relayStatus switch
    {
        RelayStatus.Stopped => text.StateOff,
        RelayStatus.SigningIn => text.StateWorking,
        RelayStatus.RunningWaitingForGame or RelayStatus.RunningConnectedToBackend => text.StateOn,
        _ => text.StateError
    };

    private static IBrush StatusBrush(RelayStatus status) => status switch
    {
        RelayStatus.BackendConnectionFailed or RelayStatus.SessionExpired or
            RelayStatus.StartFailed or RelayStatus.SettingsLoadFailed => ErrorBrush,
        RelayStatus.RunningWaitingForGame or RelayStatus.RunningConnectedToBackend => RunningBrush,
        RelayStatus.Stopped => StoppedBrush,
        _ => WorkingBrush
    };

    private void ShowError(Exception exception, bool appendRelayStartAdvice = false, IReadOnlyList<PortOwner>? owners = null)
    {
        currentError = exception;
        portOwners = owners ?? [];
        errorIncludesRelayStartAdvice = appendRelayStartAdvice;
        RenderError();
    }

    private bool errorIncludesRelayStartAdvice;

    private void RenderError()
    {
        if (currentError is null)
            return;
        var text = localization.Current;
        var message = GetErrorText(currentError);
        if (errorIncludesRelayStartAdvice)
            message = text.GetRelayStartErrorText(message);
        var ownerNames = portOwners
            .Select(owner => owner.ProcessName.Length > 0 ? owner.ProcessName : owner.ProcessId.ToString(CultureInfo.InvariantCulture))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (ownerNames.Length > 0)
            message += "\n" + text.GetPortsInUseText(ownerNames);
        ErrorText.Text = message;
        ErrorPanel.IsVisible = true;
        ClosePortOwnersButton.Content = text.GetClosePortOwnersButtonText(ownerNames);
        ClosePortOwnersButton.IsVisible = ownerNames.Length > 0;
    }

    private static IReadOnlyList<PortOwner> FindRelayPortOwners()
    {
        try
        {
            return PortOwners.FindListeners(RelayHttpPort, RelayHttpsPort);
        }
        catch (Exception)
        {
            return [];
        }
    }

    private async void OnClosePortOwnersClicked(object? sender, RoutedEventArgs e)
    {
        if (busy || service is not null)
            return;
        var owners = portOwners;
        ClosePortOwnersButton.IsEnabled = false;
        try
        {
            var current = FindRelayPortOwners();
            foreach (var owner in owners.Where(current.Contains))
            {
                bool closed;
                try
                {
                    closed = await PortOwners.CloseAsync(owner, TimeSpan.FromSeconds(5));
                }
                catch (Exception exception)
                {
                    throw new DesktopException(DesktopErrorCode.PortOwnerCouldNotClose, entryName: owner.ProcessName, innerException: exception);
                }
                if (!closed)
                    throw new DesktopException(DesktopErrorCode.PortOwnerCouldNotClose, entryName: owner.ProcessName);
            }
        }
        catch (DesktopException exception)
        {
            ShowError(exception, owners: FindRelayPortOwners());
            return;
        }
        finally
        {
            ClosePortOwnersButton.IsEnabled = true;
        }
        await ToggleAsync();
    }

    private string GetErrorText(Exception exception) => exception switch
    {
        RelayException relayException => localization.Current.GetRelayErrorText(relayException.Code, relayException.StatusCode),
        DesktopArgumentOutOfRangeException desktopArgumentException => localization.Current.GetDesktopErrorText(desktopArgumentException.Code, null, null),
        DesktopException desktopException => localization.Current.GetDesktopErrorText(desktopException.Code, desktopException.Detail, desktopException.EntryName),
        _ => exception.Message
    };

    private void HideError()
    {
        currentError = null;
        portOwners = [];
        ClosePortOwnersButton.IsVisible = false;
        errorIncludesRelayStartAdvice = false;
        ErrorText.Text = "";
        ErrorPanel.IsVisible = false;
    }

    private async void OnCopyClicked(object? sender, RoutedEventArgs e)
    {
        var clipboard = GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
            return;
        await clipboard.SetTextAsync(LaunchOptions);
        launchOptionsCopied = true;
        CopyButton.Content = localization.Current.CopiedButton;
        await Task.Delay(1200);
        launchOptionsCopied = false;
        CopyButton.Content = localization.Current.CopyButton;
    }

    private void OnHostConfigurationChanged(object? sender, TextChangedEventArgs e)
    {
        if (ReferenceEquals(sender, HostAddressEntry) &&
            HostAddressEntry.Text?.Trim() != selectedAddress?.Address)
        {
            addressStatus = AddressStatus.None;
            addressError = null;
            RenderAddressStatus();
        }
        UpdateHostCommand();
        RenderDetailedLogs();
    }

    private void OnPlayerCountChanged(object? sender, NumericUpDownValueChangedEventArgs e)
    {
        UpdateHostCommand();
    }

    private void OnBackendCommandChanged(object? sender, TextChangedEventArgs e)
    {
        UpdateStartBackendAvailability();
    }

    private async void OnDetectAddress(object? sender, RoutedEventArgs e)
    {
        var addresses = await DetectAddressesAsync();
        if (addresses.Count == 1)
            SelectAddress(addresses[0]);
        if (addresses.Count < 2)
            return;
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        foreach (var address in addresses)
            AddMenuItem(menu, $"{address.Address}   {DescribeAddress(address)}", () => SelectAddress(address));
        menu.ShowAt(DetectAddressButton);
    }

    private static void AddMenuItem(MenuFlyout menu, string text, Action chosen)
    {
        var item = new MenuItem { Header = new TextBlock { Text = text } };
        item.Click += (_, _) => chosen();
        menu.Items.Add(item);
    }

    private async Task<IReadOnlyList<HostAddress>> DetectAddressesAsync()
    {
        DetectAddressButton.IsEnabled = false;
        addressError = null;
        addressStatus = AddressStatus.Detecting;
        RenderAddressStatus();
        try
        {
            var addresses = await HostAddress.DetectAsync();
            if (addresses.Count == 0)
                throw new DesktopException(DesktopErrorCode.NoHostAddress);
            selectedAddress = addresses.FirstOrDefault(address => address.Address == HostAddressEntry.Text?.Trim());
            addressStatus = selectedAddress is not null ? AddressStatus.Selected
                : HostAddress.IsMissing(HostAddressEntry.Text) ? AddressStatus.Missing : AddressStatus.None;
            automaticAddress = addresses[0].Address;
            return addresses;
        }
        catch (Exception exception)
        {
            addressError = exception;
            addressStatus = AddressStatus.Error;
            return [];
        }
        finally
        {
            RenderAddressStatus();
            DetectAddressButton.IsEnabled = !backendHost.IsRunning;
        }
    }

    private void SelectAddress(HostAddress address)
    {
        selectedAddress = address;
        addressError = null;
        addressStatus = AddressStatus.Selected;
        HostAddressEntry.Text = address.Address;
        RenderAddressStatus();
        UpdateHostCommand();
    }

    private string DescribeAddress(HostAddress address) => address.Reach switch
    {
        AddressReach.Vpn => string.Format(CultureInfo.InvariantCulture, localization.Current.AddressVpnFormat, address.Adapter),
        AddressReach.Internet => address.Adapter,
        _ => string.Format(CultureInfo.InvariantCulture, localization.Current.AddressLanFormat, address.Adapter)
    };

    private void RenderAddressStatus()
    {
        (HostAddressStatusText.Text, HostAddressStatusText.Foreground) = addressStatus switch
        {
            AddressStatus.Detecting => (localization.Current.DetectingAddressStatus, WorkingBrush),
            AddressStatus.Selected when selectedAddress is not null =>
                (DescribeAddress(selectedAddress), selectedAddress.Reach is AddressReach.Vpn or AddressReach.Internet ? RunningBrush : WorkingBrush),
            AddressStatus.Missing => (string.Format(CultureInfo.InvariantCulture, localization.Current.AddressMissingFormat,
                HostAddressEntry.Text?.Trim(), localization.Current.DetectButton), ErrorBrush),
            AddressStatus.Error when addressError is not null => (GetErrorText(addressError), ErrorBrush),
            _ => ("", StoppedBrush)
        };
        HostAddressStatusText.IsVisible = HostAddressStatusText.Text.Length > 0;
    }

    private async void OnBrowseBackendFolder(object? sender, RoutedEventArgs e)
    {
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = localization.Current.SelectBackendFolderDialogTitle,
                AllowMultiple = false
            });
            if (folders.Count == 0)
                return;
            HostFolderEntry.Text = folders[0].Path.LocalPath;
            settings.BackendFolder = HostFolderEntry.Text;
            settings.Save();
            UpdateHostCommand();
        }
        catch (Exception exception)
        {
            SetBackendStatus(BackendStatus.Error, exception);
        }
    }

    private void UpdateHostCommand()
    {
        var folder = HostFolderEntry.Text?.Trim() ?? "";
        var address = HostAddressEntry.Text?.Trim() ?? "";
        UpdateBackendFolderStatus(folder);
        try
        {
            if (folder.Length == 0 || address.Length == 0)
            {
                BackendCommandEntry.Text = "";
                PlayerBackendUrlEntry.Text = "";
                CopyBackendUrlButton.IsEnabled = false;
                StartBackendButton.IsEnabled = false;
                return;
            }
            var players = decimal.ToInt32(PlayersEntry.Value ?? 2);
            var fillWait = decimal.ToInt32(FillWaitEntry.Value ?? 0);
            BackendCommandEntry.Text = BackendCommand.Build(folder, address, players, settings.BackendUdpLoggingAllowed, fillWait,
                HostApiKeyEntry.Text ?? "");
            if (backendStatusError is DesktopException { Code: DesktopErrorCode.InvalidServerApiKey or DesktopErrorCode.InvalidHostAddress })
                SetBackendStatus(BackendStatus.Stopped);
            PlayerBackendUrlEntry.Text = HostAddress.PlayerUrl(address);
            CopyBackendUrlButton.IsEnabled = true;
            UpdateStartBackendAvailability();
        }
        catch (Exception exception)
        {
            BackendCommandEntry.Text = "";
            PlayerBackendUrlEntry.Text = "";
            CopyBackendUrlButton.IsEnabled = false;
            SetBackendStatus(BackendStatus.Error, exception);
            StartBackendButton.IsEnabled = false;
        }
    }

    private void UpdateBackendFolderStatus(string folder)
    {
        if (folder.Length == 0)
        {
            BackendFolderStatusText.Text = "";
            BackendFolderStatusText.IsVisible = false;
            return;
        }

        var missing = true;
        try
        {
            missing = !File.Exists(BackendCommand.GetEntryPath(folder));
        }
        catch (Exception) when (folder.Length > 0)
        {
            missing = true;
        }

        BackendFolderStatusText.IsVisible = missing;
        BackendFolderStatusText.Text = missing
            ? localization.Current.GetBackendFolderMissingText(GetBackendEntryName())
            : "";
    }

    private async void OnCopyBackendUrlClicked(object? sender, RoutedEventArgs e)
    {
        var clipboard = GetTopLevel(this)?.Clipboard;
        var url = PlayerBackendUrlEntry.Text;
        if (clipboard is null || string.IsNullOrWhiteSpace(url))
            return;
        await clipboard.SetTextAsync(url);
        backendUrlCopied = true;
        CopyBackendUrlButton.Content = localization.Current.CopiedButton;
        await Task.Delay(1200);
        backendUrlCopied = false;
        CopyBackendUrlButton.Content = localization.Current.CopyButton;
    }

    private void OnGenerateApiKey(object? sender, RoutedEventArgs e)
    {
        HostApiKeyEntry.Text = BackendCommand.GenerateApiKey();
    }

    private async void OnCopyApiKeyClicked(object? sender, RoutedEventArgs e)
    {
        var clipboard = GetTopLevel(this)?.Clipboard;
        var key = HostApiKeyEntry.Text?.Trim();
        if (clipboard is null || string.IsNullOrEmpty(key))
            return;
        await clipboard.SetTextAsync(key);
        apiKeyCopied = true;
        CopyApiKeyButton.Content = localization.Current.CopiedButton;
        await Task.Delay(1200);
        apiKeyCopied = false;
        CopyApiKeyButton.Content = localization.Current.CopyButton;
    }

    private async void OnStartBackend(object? sender, RoutedEventArgs e)
    {
        if (!HostAddress.IsMissing(HostAddressEntry.Text))
        {
            StartBackend();
            return;
        }
        StartBackendButton.IsEnabled = false;
        var addresses = await DetectAddressesAsync();
        UpdateStartBackendAvailability();
        var menu = new MenuFlyout { Placement = PlacementMode.TopEdgeAlignedLeft };
        foreach (var address in addresses)
            AddMenuItem(menu, $"{address.Address}   {DescribeAddress(address)}", () =>
            {
                SelectAddress(address);
                StartBackend();
            });
        AddMenuItem(menu, HostAddressEntry.Text?.Trim() ?? "", StartBackend);
        menu.ShowAt(StartBackendButton);
    }

    private void StartBackend()
    {
        try
        {
            var folder = HostFolderEntry.Text?.Trim() ?? "";
            var command = BackendCommandEntry.Text ?? "";
            var backendUrl = PlayerBackendUrlEntry.Text?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(backendUrl))
                throw new DesktopException(DesktopErrorCode.BackendUrlRequired);
            var address = HostAddressEntry.Text?.Trim() ?? "";
            settings.BackendFolder = folder;
            settings.HostAddress = address == automaticAddress ? "" : address;
            settings.BackendAddress = backendUrl;
            settings.BackendPlayers = decimal.ToInt32(PlayersEntry.Value ?? 2);
            settings.BackendFillWaitSeconds = decimal.ToInt32(FillWaitEntry.Value ?? 0);
            settings.Save();
            SetDetailedLogsMarker(settings.DetailedLogsEnabled);
            backendHost.Start(folder, command);
            BackendEntry.Text = backendUrl;
            ServerApiKeyEntry.Text = BackendCommand.ValidateApiKey(HostApiKeyEntry.Text);
            SetBackendStatus(BackendStatus.Running);
        }
        catch (Exception exception)
        {
            SetBackendStatus(BackendStatus.Error, exception);
        }
    }

    private async void OnStopBackend(object? sender, RoutedEventArgs e)
    {
        StopBackendButton.IsEnabled = false;
        SetBackendStatus(BackendStatus.Stopping);
        try
        {
            await backendHost.StopAsync();
            SetBackendStatus(BackendStatus.Stopped);
        }
        catch (Exception exception)
        {
            SetBackendStatus(BackendStatus.Error, exception);
        }
        UpdateStartBackendAvailability();
    }

    private void SetBackendStatus(BackendStatus status, Exception? exception = null)
    {
        backendStatus = status;
        backendStatusError = exception;
        RenderBackendStatus();
    }

    private void RenderBackendStatus()
    {
        switch (backendStatus)
        {
            case BackendStatus.Running:
                BackendHostStatusText.Text = localization.Current.BackendRunningStatus;
                BackendHostStatusText.Foreground = RunningBrush;
                break;
            case BackendStatus.Stopping:
                BackendHostStatusText.Text = localization.Current.BackendStoppingStatus;
                BackendHostStatusText.Foreground = WorkingBrush;
                break;
            case BackendStatus.Error when backendStatusError is not null:
                BackendHostStatusText.Text = GetErrorText(backendStatusError);
                BackendHostStatusText.Foreground = ErrorBrush;
                break;
            default:
                BackendHostStatusText.Text = localization.Current.BackendStoppedStatus;
                BackendHostStatusText.Foreground = StoppedBrush;
                break;
        }
        RenderFooter();
    }

    private void OnBackendRunningChanged(bool running)
    {
        Dispatcher.UIThread.Post(() => SetBackendRunning(running));
    }

    private void SetBackendRunning(bool running)
    {
        HostFolderEntry.IsEnabled = !running;
        BrowseBackendButton.IsEnabled = !running;
        HostAddressEntry.IsEnabled = !running;
        PlayersEntry.IsEnabled = !running;
        FillWaitEntry.IsEnabled = !running;
        HostApiKeyEntry.IsEnabled = !running;
        GenerateApiKeyButton.IsEnabled = !running;
        UdpLoggingButton.IsEnabled = !running;
        DetectAddressButton.IsEnabled = !running;
        StartBackendButton.IsEnabled = !running;
        StopBackendButton.IsEnabled = running;
        if (!running)
        {
            SetBackendStatus(BackendStatus.Stopped);
            UpdateStartBackendAvailability();
        }
    }

    private void UpdateStartBackendAvailability()
    {
        var folder = HostFolderEntry.Text?.Trim().Trim('"') ?? "";
        StartBackendButton.IsEnabled = !backendHost.IsRunning &&
                                       !string.IsNullOrWhiteSpace(BackendCommandEntry.Text) &&
                                       File.Exists(BackendCommand.GetEntryPath(folder));
    }

    private void StopForShutdown()
    {
        var old = service;
        service = null;
        var bots = Bots.Host;
        Bots.Host = null;
        backendHost.RunningChanged -= OnBackendRunningChanged;
        Task.Run(async () =>
        {
            if (bots is not null)
                await Task.WhenAny(bots.DisposeAsync().AsTask(), Task.Delay(BotLeaveLimit));
            if (old is not null)
                await old.DisposeAsync();
            await backendHost.DisposeAsync();
        }).GetAwaiter().GetResult();
    }

    private enum AddressStatus
    {
        None,
        Detecting,
        Selected,
        Missing,
        Error
    }

    private enum BackendStatus
    {
        Stopped,
        Running,
        Stopping,
        Error
    }
}
