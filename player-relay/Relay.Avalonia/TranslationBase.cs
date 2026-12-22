using System.Globalization;
using ReVerse.Relay;

namespace ReVerse.Relay.Desktop;

public abstract class TranslationBase : ITranslation
{
    public abstract string Code { get; }
    public abstract string LanguageName { get; }
    public abstract string WindowTitle { get; }
    public abstract string BrandPrefix { get; }
    public abstract string BrandAccent { get; }
    public abstract string BrandSuffix { get; }
    public abstract string DiscordTooltip { get; }
    public abstract string LanguageSelectorTooltip { get; }
    public abstract string PlayTab { get; }
    public abstract string HostTab { get; }
    public abstract string BotsTab { get; }
    public abstract string FooterRelay { get; }
    public abstract string FooterBackend { get; }
    public abstract string FooterBots { get; }
    public abstract string StateOff { get; }
    public abstract string StateOn { get; }
    public abstract string StateWorking { get; }
    public abstract string StateError { get; }
    public abstract string BotsTitle { get; }
    public abstract string BotsDescription { get; }
    public abstract string BotPasscodeLabel { get; }
    public abstract string BotPasscodePlaceholder { get; }
    public abstract string BotPasscodeTooltip { get; }
    public abstract string BotCountLabel { get; }
    public abstract string BotSkillLabel { get; }
    public abstract string BotSkillEasy { get; }
    public abstract string BotSkillNormal { get; }
    public abstract string BotSkillHard { get; }
    public abstract string BotSkillExpert { get; }
    public abstract string BotCharactersLabel { get; }
    public abstract string BotCharactersTooltip { get; }
    public abstract string AddBotsButton { get; }
    public abstract string RemoveBotsButton { get; }
    public abstract string CancelButton { get; }
    public abstract string BotsRemoveWarning { get; }
    public abstract string BotsMissingFormat { get; }
    public abstract string BotsConnecting { get; }
    public abstract string BotsIncompatibleFormat { get; }
    public abstract string BotsStoppedFormat { get; }
    public abstract string CheckAgainButton { get; }
    public abstract string BotsEmpty { get; }
    public abstract string BotNameFormat { get; }
    public abstract string BotJoining { get; }
    public abstract string BotInLobby { get; }
    public abstract string BotPlaying { get; }
    public abstract string BotFailed { get; }
    public abstract string BotCharactersNone { get; }
    public abstract string BotCharactersTested { get; }
    public abstract string BotCharactersUntested { get; }
    public abstract string BotUntestedNote { get; }
    public abstract string BotSelectAll { get; }
    public abstract string BotClearSelection { get; }
    public abstract string RemoveBotTooltip { get; }
    public abstract string RemoveButton { get; }
    public abstract string BotRemoveWarningFormat { get; }
    public abstract string BotQueued { get; }
    public abstract string BotLoading { get; }
    public abstract string BotLeaving { get; }
    public abstract string BotLeft { get; }
    public abstract string BotNextCharacterFormat { get; }
    public abstract string BotHostLeft { get; }
    public abstract string BotWrongPasscode { get; }
    public abstract string BotLobbyFull { get; }
    public abstract string BotHostNotReady { get; }
    public abstract string BotNotAccepted { get; }
    public abstract string BotConnectionLost { get; }
    public abstract string BotsServerUnreachable { get; }
    public abstract string BotsWrongApiKey { get; }
    public abstract string PlayerRelayTitle { get; }
    public abstract string PlayerRelayDescription { get; }
    public abstract string UsernameLabel { get; }
    public abstract string UsernamePlaceholder { get; }
    public abstract string BackendServerLabel { get; }
    public abstract string BackendServerPlaceholder { get; }
    public abstract string BackendServerTooltip { get; }
    public abstract string SteamLaunchOptionLabel { get; }
    public abstract string SteamLaunchOptionTooltip { get; }
    public abstract string CopyButton { get; }
    public abstract string CopiedButton { get; }
    public abstract string CopyLaunchOptionTooltip { get; }
    public abstract string StartRelayButton { get; }
    public abstract string StopRelayButton { get; }
    public abstract string StartRelayTooltip { get; }
    public abstract string StopRelayTooltip { get; }
    public abstract string StartGameButton { get; }
    public abstract string StartGameTooltip { get; }
    public abstract string OpenGameFolderButton { get; }
    public abstract string OpenGameFolderTooltip { get; }
    public virtual string DetailedLogsOnButton => "DETAILED LOGS: ON";
    public virtual string DetailedLogsOffButton => "DETAILED LOGS: OFF";
    public virtual string DetailedLogsDescription => "Records full URLs, headers, bodies, WebSocket messages and signaling packets, including credentials.";
    public virtual string DetailedLogsPathLabel => "Log folder";
    public abstract string StatusStopped { get; }
    public abstract string StatusSigningIn { get; }
    public abstract string StatusRunningWaitingForGame { get; }
    public abstract string StatusRunningConnectedToBackend { get; }
    public abstract string StatusBackendConnectionFailed { get; }
    public abstract string StatusSessionExpired { get; }
    public abstract string StatusStartFailed { get; }
    public abstract string RelayPorts { get; }
    public abstract string UdpLoggingOnButton { get; }
    public abstract string UdpLoggingOffButton { get; }
    public abstract string UdpLoggingDescription { get; }
    public abstract string BackendHostTitle { get; }
    public abstract string BackendHostDescription { get; }
    public abstract string BackendFolderLabel { get; }
    public abstract string BackendFolderTooltip { get; }
    public abstract string BackendFolderPlaceholder { get; }
    public abstract string BrowseButton { get; }
    public abstract string GuideButton { get; }
    public abstract string GuideTooltip { get; }
    public abstract string BrowseBackendTooltip { get; }
    public abstract string ZeroTierAddressLabel { get; }
    public abstract string ZeroTierAddressTooltip { get; }
    public abstract string ZeroTierAddressPlaceholder { get; }
    public abstract string DetectButton { get; }
    public abstract string DetectAddressTooltip { get; }
    public abstract string PlayersLabel { get; }
    public abstract string PlayersTooltip { get; }
    public abstract string FillWaitLabel { get; }
    public abstract string FillWaitTooltip { get; }
    public abstract string PlayerConnectionUrlLabel { get; }
    public abstract string PlayerConnectionUrlPlaceholder { get; }
    public abstract string CopyPlayerUrlTooltip { get; }
    public abstract string PlayerConnectionUrlDescription { get; }
    public abstract string AdvancedCommandHeader { get; }
    public abstract string StartBackendButton { get; }
    public abstract string StartBackendTooltip { get; }
    public abstract string StopBackendButton { get; }
    public abstract string StopBackendTooltip { get; }
    public abstract string BackendStoppedStatus { get; }
    public abstract string BackendRunningStatus { get; }
    public abstract string BackendStoppingStatus { get; }
    public abstract string BackendPorts { get; }
    public abstract string PleaseWait { get; }
    public abstract string SettingsLoadFailureStatus { get; }
    public abstract string DetectingZeroTierStatus { get; }
    public abstract string ZeroTierDetectedStatus { get; }
    public abstract string SelectBackendFolderDialogTitle { get; }
    public abstract string BackendFolderMissingFormat { get; }
    public abstract string RelayStartErrorSuffix { get; }
    public abstract string ErrorInvalidUsername { get; }
    public abstract string ErrorInvalidBackendUrl { get; }
    public abstract string ErrorSavedSettingsEmpty { get; }
    public abstract string ErrorRelayAlreadyRunning { get; }
    public abstract string ErrorBackendPointsToRelay { get; }
    public abstract string ErrorAccountSignInFailedFormat { get; }
    public abstract string ErrorBackendEmptyAccountResponse { get; }
    public abstract string ErrorBackendInvalidAccountResponse { get; }
    public abstract string ErrorDetectionTimedOut { get; }
    public abstract string ErrorIpconfigCouldNotStart { get; }
    public abstract string ErrorIpconfigFailed { get; }
    public abstract string ErrorIpconfigFailedFormat { get; }
    public abstract string ErrorNoZeroTierAddress { get; }
    public abstract string ErrorInvalidPlayerCount { get; }
    public abstract string ErrorInvalidFillWait { get; }
    public abstract string ErrorInvalidZeroTierAddress { get; }
    public abstract string ErrorBackendFolderDoesNotExist { get; }
    public abstract string ErrorBackendExecutableMissingFormat { get; }
    public abstract string ErrorBackendCommandRequired { get; }
    public abstract string ErrorBackendAlreadyRunning { get; }
    public abstract string ErrorBackendProcessCouldNotStart { get; }
    public abstract string PortsInUseFormat { get; }
    public abstract string ClosePortOwnersButtonFormat { get; }
    public abstract string ErrorPortOwnerCouldNotCloseFormat { get; }
    public abstract string AlreadyRunningMessage { get; }
    public abstract string ErrorBackendExecutablePermission { get; }
    public abstract string ErrorBackendUrlRequired { get; }
    public abstract string ServerApiKeyLabel { get; }
    public abstract string ServerApiKeyPlaceholder { get; }
    public abstract string ServerApiKeyTooltip { get; }
    public abstract string HostApiKeyPlaceholder { get; }
    public abstract string HostApiKeyTooltip { get; }
    public abstract string GenerateButton { get; }
    public abstract string GenerateApiKeyTooltip { get; }
    public abstract string CopyApiKeyTooltip { get; }
    public abstract string ErrorInvalidServerApiKey { get; }
    public abstract string ErrorServerApiKeyRejected { get; }
    public abstract string ErrorServerUnreachable { get; }
    public abstract string ErrorInvalidHostApiKey { get; }
    public abstract string ErrorGameCouldNotStart { get; }
    public abstract string ErrorGameFolderNotFound { get; }

    public string GetRelayStatusText(RelayStatus status) => status switch
    {
        RelayStatus.SigningIn => StatusSigningIn,
        RelayStatus.RunningWaitingForGame => StatusRunningWaitingForGame,
        RelayStatus.RunningConnectedToBackend => StatusRunningConnectedToBackend,
        RelayStatus.BackendConnectionFailed => StatusBackendConnectionFailed,
        RelayStatus.SessionExpired => StatusSessionExpired,
        RelayStatus.StartFailed => StatusStartFailed,
        RelayStatus.SettingsLoadFailed => SettingsLoadFailureStatus,
        _ => StatusStopped
    };

    public string GetRelayErrorText(RelayErrorCode code, int? statusCode) => code switch
    {
        RelayErrorCode.InvalidUsername => ErrorInvalidUsername,
        RelayErrorCode.InvalidBackendUrl => ErrorInvalidBackendUrl,
        RelayErrorCode.SavedSettingsEmpty => ErrorSavedSettingsEmpty,
        RelayErrorCode.RelayAlreadyRunning => ErrorRelayAlreadyRunning,
        RelayErrorCode.BackendPointsToRelay => ErrorBackendPointsToRelay,
        RelayErrorCode.AccountSignInFailed => string.Format(CultureInfo.InvariantCulture, ErrorAccountSignInFailedFormat, statusCode ?? 0),
        RelayErrorCode.BackendEmptyAccountResponse => ErrorBackendEmptyAccountResponse,
        RelayErrorCode.BackendInvalidAccountResponse => ErrorBackendInvalidAccountResponse,
        RelayErrorCode.InvalidServerApiKey => ErrorInvalidServerApiKey,
        RelayErrorCode.ServerApiKeyRejected => ErrorServerApiKeyRejected,
        RelayErrorCode.ServerUnreachable => ErrorServerUnreachable,
        _ => code.ToString()
    };

    public string GetDesktopErrorText(DesktopErrorCode code, string? detail, string? entryName) => code switch
    {
        DesktopErrorCode.DetectionTimedOut => ErrorDetectionTimedOut,
        DesktopErrorCode.IpconfigCouldNotStart => ErrorIpconfigCouldNotStart,
        DesktopErrorCode.IpconfigFailed => string.IsNullOrWhiteSpace(detail)
            ? ErrorIpconfigFailed
            : string.Format(CultureInfo.InvariantCulture, ErrorIpconfigFailedFormat, detail),
        DesktopErrorCode.NoZeroTierAddress => ErrorNoZeroTierAddress,
        DesktopErrorCode.InvalidPlayerCount => ErrorInvalidPlayerCount,
        DesktopErrorCode.InvalidFillWait => ErrorInvalidFillWait,
        DesktopErrorCode.InvalidZeroTierAddress => ErrorInvalidZeroTierAddress,
        DesktopErrorCode.BackendFolderDoesNotExist => ErrorBackendFolderDoesNotExist,
        DesktopErrorCode.BackendExecutableMissing => string.Format(CultureInfo.InvariantCulture, ErrorBackendExecutableMissingFormat, entryName ?? "ReVerse.Capture"),
        DesktopErrorCode.BackendCommandRequired => ErrorBackendCommandRequired,
        DesktopErrorCode.BackendAlreadyRunning => ErrorBackendAlreadyRunning,
        DesktopErrorCode.BackendProcessCouldNotStart => ErrorBackendProcessCouldNotStart,
        DesktopErrorCode.BackendExecutablePermission => ErrorBackendExecutablePermission,
        DesktopErrorCode.BackendUrlRequired => ErrorBackendUrlRequired,
        DesktopErrorCode.InvalidServerApiKey => ErrorInvalidHostApiKey,
        DesktopErrorCode.GameCouldNotStart => ErrorGameCouldNotStart,
        DesktopErrorCode.GameFolderNotFound => ErrorGameFolderNotFound,
        DesktopErrorCode.PortOwnerCouldNotClose => string.Format(CultureInfo.InvariantCulture, ErrorPortOwnerCouldNotCloseFormat, entryName ?? ""),
        _ => code.ToString()
    };

    public string GetBackendFolderMissingText(string entryName) =>
        string.Format(CultureInfo.InvariantCulture, BackendFolderMissingFormat, entryName);

    public string GetRelayStartErrorText(string details) =>
        string.IsNullOrWhiteSpace(details) ? RelayStartErrorSuffix : $"{details} {RelayStartErrorSuffix}";

    public string GetPortsInUseText(IEnumerable<string> processNames) =>
        string.Format(CultureInfo.InvariantCulture, PortsInUseFormat, string.Join(", ", processNames));

    public string GetClosePortOwnersButtonText(IEnumerable<string> processNames) =>
        string.Format(CultureInfo.InvariantCulture, ClosePortOwnersButtonFormat, string.Join(", ", processNames).ToUpperInvariant());
}
