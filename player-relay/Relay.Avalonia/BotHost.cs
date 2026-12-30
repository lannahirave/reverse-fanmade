namespace ReVerse.Relay.Desktop;

public enum BotAvailability
{
    Missing,
    Connecting,
    Connected,
    Incompatible,
    Stopped
}

public enum BotState
{
    Queued,
    Joining,
    Searching,
    InLobby,
    Loading,
    Playing,
    Left,
    Failed
}

public enum BotSkill
{
    Easy,
    Normal,
    Hard,
    Expert,
    Nightmare
}

public enum BotProblem
{
    None,
    HostLeft,
    WrongPasscode,
    LobbyFull,
    NoPublicBots,
    Refused,
    ServerUnreachable,
    WrongApiKey,
    HostNotReady,
    NotAccepted,
    ConnectionLost,
    Unexpected
}

public sealed record BotCharacter(string Id, string Name, bool Tested);

public sealed record BotStatus(int Number, BotSkill Skill, BotCharacter Character, BotCharacter NextCharacter, BotState State, BotProblem Problem)
{
    public bool Active => State is not (BotState.Left or BotState.Failed);
    public bool Ready => State is BotState.Searching or BotState.InLobby || InMatch;
    public bool InMatch => State is BotState.Loading or BotState.Playing;
}

public sealed record BotRequest(string? Passcode, int Count, BotSkill Skill, IReadOnlyList<string> Characters);

public interface IBotHost : IAsyncDisposable
{
    int MaxBots { get; }
    bool PublicMatches { get; }
    IReadOnlyList<BotCharacter> Characters { get; }
    IReadOnlyList<BotSkill> Skills { get; }
    IReadOnlyList<BotStatus> Bots { get; }
    event Action? Changed;
    Task AddAsync(BotRequest request);
    void SetCharacter(int number, string? characterId);
    Task RemoveAsync(int number);
    Task RemoveAllAsync();
}
