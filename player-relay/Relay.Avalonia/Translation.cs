using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using ReVerse.Relay;

namespace ReVerse.Relay.Desktop;

public sealed class Translation
{
    public required string DiscordTooltip { get; init; }
    public required string LanguageSelectorTooltip { get; init; }
    public required string LanguageSearchPlaceholder { get; init; }
    public required string LanguageSearchEmpty { get; init; }
    public required string PlayTab { get; init; }
    public required string HostTab { get; init; }
    public required string BotsTab { get; init; }
    public required string FooterRelay { get; init; }
    public required string FooterBackend { get; init; }
    public required string FooterBots { get; init; }
    public required string StateOff { get; init; }
    public required string StateOn { get; init; }
    public required string StateWorking { get; init; }
    public required string StateError { get; init; }
    public required string BotsTitle { get; init; }
    public required string BotsDescription { get; init; }
    public required string BotPasscodeLabel { get; init; }
    public required string BotPasscodePlaceholder { get; init; }
    public required string BotPasscodeTooltip { get; init; }
    public required string BotCountLabel { get; init; }
    public required string BotSkillLabel { get; init; }
    public required string BotSkillEasy { get; init; }
    public required string BotSkillNormal { get; init; }
    public required string BotSkillHard { get; init; }
    public required string BotSkillExpert { get; init; }
    public required string BotCharactersLabel { get; init; }
    public required string BotCharactersTooltip { get; init; }
    public required string AddBotsButton { get; init; }
    public required string RemoveBotsButton { get; init; }
    public required string CancelButton { get; init; }
    public required string BotsRemoveWarning { get; init; }
    public required string BotsMissingFormat { get; init; }
    public required string BotsConnecting { get; init; }
    public required string BotsIncompatibleFormat { get; init; }
    public required string BotsStoppedFormat { get; init; }
    public required string CheckAgainButton { get; init; }
    public required string BotsEmpty { get; init; }
    public required string BotNameFormat { get; init; }
    public required string BotJoining { get; init; }
    public required string BotInLobby { get; init; }
    public required string BotPlaying { get; init; }
    public required string BotFailed { get; init; }
    public required string BotCharactersNone { get; init; }
    public required string BotCharactersTested { get; init; }
    public required string BotCharactersUntested { get; init; }
    public required string BotUntestedNote { get; init; }
    public required string BotSelectAll { get; init; }
    public required string BotClearSelection { get; init; }
    public required string RemoveBotTooltip { get; init; }
    public required string RemoveButton { get; init; }
    public required string BotRemoveWarningFormat { get; init; }
    public required string BotQueued { get; init; }
    public required string BotLoading { get; init; }
    public required string BotLeaving { get; init; }
    public required string BotLeft { get; init; }
    public required string BotNextCharacterFormat { get; init; }
    public required string BotHostLeft { get; init; }
    public required string BotWrongPasscode { get; init; }
    public required string BotLobbyFull { get; init; }
    public required string BotHostNotReady { get; init; }
    public required string BotNotAccepted { get; init; }
    public required string BotConnectionLost { get; init; }
    public required string BotsServerUnreachable { get; init; }
    public required string BotsWrongApiKey { get; init; }
    public required string PlayerRelayTitle { get; init; }
    public required string PlayerRelayDescription { get; init; }
    public required string UsernameLabel { get; init; }
    public required string UsernamePlaceholder { get; init; }
    public required string BackendServerLabel { get; init; }
    public required string BackendServerTooltip { get; init; }
    public required string SteamLaunchOptionLabel { get; init; }
    public required string SteamLaunchOptionTooltip { get; init; }
    public required string CopyButton { get; init; }
    public required string CopiedButton { get; init; }
    public required string CopyLaunchOptionTooltip { get; init; }
    public required string StartRelayButton { get; init; }
    public required string StopRelayButton { get; init; }
    public required string StartRelayTooltip { get; init; }
    public required string StopRelayTooltip { get; init; }
    public required string StartGameButton { get; init; }
    public required string StartGameTooltip { get; init; }
    public required string DetailedLogsOnButton { get; init; }
    public required string OpenGameFolderButton { get; init; }
    public required string OpenGameFolderTooltip { get; init; }
    public required string DetailedLogsOffButton { get; init; }
    public required string DetailedLogsDescription { get; init; }
    public required string DetailedLogsPathLabel { get; init; }
    public required string StatusStopped { get; init; }
    public required string StatusSigningIn { get; init; }
    public required string StatusRunningWaitingForGame { get; init; }
    public required string StatusRunningConnectedToBackend { get; init; }
    public required string StatusBackendConnectionFailed { get; init; }
    public required string StatusSessionExpired { get; init; }
    public required string StatusStartFailed { get; init; }
    public required string RelayPorts { get; init; }
    public required string UdpLoggingOnButton { get; init; }
    public required string UdpLoggingOffButton { get; init; }
    public required string UdpLoggingDescription { get; init; }
    public required string BackendHostTitle { get; init; }
    public required string BackendHostDescription { get; init; }
    public required string BackendFolderLabel { get; init; }
    public required string BackendFolderTooltip { get; init; }
    public required string BackendFolderPlaceholder { get; init; }
    public required string BrowseButton { get; init; }
    public required string BrowseBackendTooltip { get; init; }
    public required string GuideButton { get; init; }
    public required string GuideTooltip { get; init; }
    public required string ZeroTierAddressLabel { get; init; }
    public required string ZeroTierAddressTooltip { get; init; }
    public required string DetectButton { get; init; }
    public required string DetectAddressTooltip { get; init; }
    public required string PlayersLabel { get; init; }
    public required string PlayersTooltip { get; init; }
    public required string FillWaitLabel { get; init; }
    public required string FillWaitTooltip { get; init; }
    public required string PlayerConnectionUrlLabel { get; init; }
    public required string PlayerConnectionUrlPlaceholder { get; init; }
    public required string CopyPlayerUrlTooltip { get; init; }
    public required string PlayerConnectionUrlDescription { get; init; }
    public required string AdvancedCommandHeader { get; init; }
    public required string StartBackendButton { get; init; }
    public required string StartBackendTooltip { get; init; }
    public required string StopBackendButton { get; init; }
    public required string StopBackendTooltip { get; init; }
    public required string BackendStoppedStatus { get; init; }
    public required string BackendRunningStatus { get; init; }
    public required string BackendStoppingStatus { get; init; }
    public required string PleaseWait { get; init; }
    public required string SettingsLoadFailureStatus { get; init; }
    public required string DetectingZeroTierStatus { get; init; }
    public required string ZeroTierDetectedStatus { get; init; }
    public required string SelectBackendFolderDialogTitle { get; init; }
    public required string BackendFolderMissingFormat { get; init; }
    public required string RelayStartErrorSuffix { get; init; }
    public required string ErrorInvalidUsername { get; init; }
    public required string ErrorInvalidBackendUrl { get; init; }
    public required string ErrorSavedSettingsEmpty { get; init; }
    public required string ErrorRelayAlreadyRunning { get; init; }
    public required string ErrorBackendPointsToRelay { get; init; }
    public required string ErrorAccountSignInFailedFormat { get; init; }
    public required string ErrorBackendEmptyAccountResponse { get; init; }
    public required string ErrorBackendInvalidAccountResponse { get; init; }
    public required string ErrorDetectionTimedOut { get; init; }
    public required string ErrorIpconfigCouldNotStart { get; init; }
    public required string ErrorIpconfigFailed { get; init; }
    public required string ErrorIpconfigFailedFormat { get; init; }
    public required string ErrorNoZeroTierAddress { get; init; }
    public required string ErrorInvalidPlayerCount { get; init; }
    public required string ErrorInvalidFillWait { get; init; }
    public required string ErrorInvalidZeroTierAddress { get; init; }
    public required string ErrorBackendFolderDoesNotExist { get; init; }
    public required string ErrorBackendExecutableMissingFormat { get; init; }
    public required string ErrorBackendCommandRequired { get; init; }
    public required string ErrorBackendAlreadyRunning { get; init; }
    public required string ErrorBackendProcessCouldNotStart { get; init; }
    public required string PortsInUseFormat { get; init; }
    public required string ClosePortOwnersButtonFormat { get; init; }
    public required string ErrorPortOwnerCouldNotCloseFormat { get; init; }
    public required string AlreadyRunningMessage { get; init; }
    public required string ErrorBackendExecutablePermission { get; init; }
    public required string ErrorBackendUrlRequired { get; init; }
    public required string ServerApiKeyLabel { get; init; }
    public required string ServerApiKeyPlaceholder { get; init; }
    public required string ServerApiKeyTooltip { get; init; }
    public required string HostApiKeyPlaceholder { get; init; }
    public required string HostApiKeyTooltip { get; init; }
    public required string GenerateButton { get; init; }
    public required string GenerateApiKeyTooltip { get; init; }
    public required string CopyApiKeyTooltip { get; init; }
    public required string ErrorInvalidServerApiKey { get; init; }
    public required string ErrorServerApiKeyRejected { get; init; }
    public required string ErrorServerUnreachable { get; init; }
    public required string ErrorInvalidHostApiKey { get; init; }
    public required string ErrorGameCouldNotStart { get; init; }
    public required string ErrorGameFolderNotFound { get; init; }

    public static Translation Load(string code)
    {
        using var file = typeof(Translation).Assembly.GetManifestResourceStream($"Languages.{code}.json")
            ?? throw new InvalidOperationException("Missing translation: " + code);
        return JsonSerializer.Deserialize(file, TranslationJsonContext.Default.Translation)!;
    }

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

[JsonSourceGenerationOptions(UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(Translation))]
internal sealed partial class TranslationJsonContext : JsonSerializerContext;
