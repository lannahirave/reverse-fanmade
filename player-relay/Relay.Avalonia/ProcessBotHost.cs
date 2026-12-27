using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Threading.Channels;

namespace ReVerse.Relay.Desktop;

public sealed partial class ProcessBotHost : IBotHost
{
    private const int Protocol = 1;
    private static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan ExitLimit = TimeSpan.FromSeconds(6);
    private readonly Process process;
    private readonly StreamReader output;
    private readonly StreamWriter input;
    private readonly Channel<string> commands = Channel.CreateUnbounded<string>(new() { SingleReader = true });
    private readonly Func<(Uri Server, string ApiKey)> server;
    private readonly TaskCompletionSource<Message> hello = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly object gate = new();
    private readonly Dictionary<int, TaskCompletionSource> pending = [];
    private readonly Dictionary<int, (int Command, BotCharacter Character)> choices = [];
    private IReadOnlyList<BotStatus> bots = [];
    private int lastCommand;
    private bool ended;
    private bool disposed;

    private ProcessBotHost(Process process, Func<(Uri Server, string ApiKey)> server)
    {
        this.process = process;
        output = process.StandardOutput;
        input = process.StandardInput;
        this.server = server;
    }

    public static string ProgramName => OperatingSystem.IsWindows() ? "ReVerse.Bot.exe" : "ReVerse.Bot";
    public static string ProgramPath => Path.Combine(AppContext.BaseDirectory, ProgramName);

    public int MaxBots { get; private set; }
    public bool PublicMatches { get; private set; }
    public IReadOnlyList<BotCharacter> Characters { get; private set; } = [];
    public IReadOnlyList<BotSkill> Skills { get; private set; } = [];
    public event Action? Changed;
    public event Action? Exited;

    public bool HasEnded
    {
        get
        {
            lock (gate)
                return ended;
        }
    }

    public IReadOnlyList<BotStatus> Bots
    {
        get
        {
            lock (gate)
                return bots.Select(WithChoice).ToArray();
        }
    }

    public static async Task<ProcessBotHost> StartAsync(string path, Func<(Uri Server, string ApiKey)> server)
    {
        var start = new ProcessStartInfo(path)
        {
            ArgumentList = { "--serve" },
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8
        };
        var process = await Task.Run(() => Process.Start(start)) ?? throw new InvalidOperationException("The bots program did not start.");
        var host = new ProcessBotHost(process, server);
        _ = Task.Run(host.ReadAsync);
        _ = Task.Run(host.WriteAsync);
        try
        {
            var message = await host.hello.Task.WaitAsync(StartLimit);
            if (message.Protocol != Protocol || message.MaxBots < 1 || message.Characters is not { Length: > 0 })
                throw new InvalidDataException("The bots program uses another protocol version.");
            host.MaxBots = message.MaxBots;
            host.PublicMatches = message.PublicMatches;
            host.Characters = message.Characters;
            host.Skills = Enum.GetValues<BotSkill>().Where(skill => message.Skills?.Contains(skill.ToString()) ?? true).ToArray();
            if (host.Skills.Count == 0)
                throw new InvalidDataException("The bots program has no known skill level.");
            return host;
        }
        catch
        {
            await host.DisposeAsync();
            throw;
        }
    }

    public Task AddAsync(BotRequest request)
    {
        var (address, key) = server();
        return SendAsync(id => new JsonObject
        {
            ["id"] = id,
            ["command"] = "add",
            ["server"] = address.ToString(),
            ["apiKey"] = key,
            ["passcode"] = request.Passcode,
            ["public"] = request.Passcode is null,
            ["count"] = request.Count,
            ["skill"] = request.Skill.ToString(),
            ["characters"] = new JsonArray([.. request.Characters])
        });
    }

    public void SetCharacter(int number, string? characterId)
    {
        if (Characters.FirstOrDefault(character => character.Id == characterId) is not { } character)
            return;
        var command = 0;
        var answered = SendAsync(id =>
        {
            command = id;
            choices[number] = (id, character);
            return new JsonObject { ["id"] = id, ["command"] = "setCharacter", ["number"] = number, ["character"] = character.Id };
        });
        _ = ForgetChoiceAsync();

        async Task ForgetChoiceAsync()
        {
            try
            {
                await answered;
            }
            catch (InvalidOperationException)
            {
            }
            lock (gate)
                if (choices.TryGetValue(number, out var choice) && choice.Command == command)
                    choices.Remove(number);
            Changed?.Invoke();
        }
    }

    public Task RemoveAsync(int number) => SendAsync(id => new JsonObject { ["id"] = id, ["command"] = "remove", ["number"] = number });

    public Task RemoveAllAsync() => SendAsync(id => new JsonObject { ["id"] = id, ["command"] = "removeAll" });

    public async ValueTask DisposeAsync()
    {
        lock (gate)
        {
            if (disposed)
                return;
            disposed = true;
        }
        commands.Writer.TryComplete();
        using var limit = new CancellationTokenSource(ExitLimit);
        try
        {
            await process.WaitForExitAsync(limit.Token);
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill();
            }
            catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
            }
        }
        process.Dispose();
    }

    private BotStatus WithChoice(BotStatus bot) => !choices.TryGetValue(bot.Number, out var choice)
        ? bot
        : bot with { NextCharacter = choice.Character, Character = bot.InMatch ? bot.Character : choice.Character };

    private Task SendAsync(Func<int, JsonObject> command)
    {
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (gate)
        {
            if (ended || disposed)
                return Task.CompletedTask;
            var id = ++lastCommand;
            var line = command(id).ToJsonString();
            pending[id] = answer;
            commands.Writer.TryWrite(line);
        }
        return answer.Task;
    }

    private async Task WriteAsync()
    {
        try
        {
            await foreach (var line in commands.Reader.ReadAllAsync())
                await input.WriteLineAsync(line);
        }
        catch (IOException)
        {
        }
        try
        {
            input.Close();
        }
        catch (IOException)
        {
        }
    }

    private async Task ReadAsync()
    {
        try
        {
            while (await output.ReadLineAsync() is { } line)
                Handle(line);
        }
        catch (IOException)
        {
        }
        TaskCompletionSource[] open;
        lock (gate)
        {
            ended = true;
            open = [.. pending.Values];
            pending.Clear();
            choices.Clear();
            bots = [];
        }
        commands.Writer.TryComplete();
        foreach (var answer in open)
            answer.TrySetResult();
        hello.TrySetException(new InvalidDataException("The bots program ended without an answer."));
        _ = hello.Task.Exception;
        Changed?.Invoke();
        Exited?.Invoke();
    }

    private void Handle(string line)
    {
        Message? message;
        try
        {
            message = JsonSerializer.Deserialize(line, BotJsonContext.Default.Message);
        }
        catch (JsonException)
        {
            return;
        }
        switch (message?.Type)
        {
            case "hello":
                hello.TrySetResult(message);
                break;
            case "bots" when message.Bots is not null:
                var current = message.Bots.Select(Convert).ToArray();
                lock (gate)
                    bots = current;
                Changed?.Invoke();
                break;
            case "done":
                TaskCompletionSource? answer;
                lock (gate)
                    pending.Remove(message.Id, out answer);
                if (message.Error is null)
                    answer?.TrySetResult();
                else
                    answer?.TrySetException(new InvalidOperationException(message.Error));
                break;
        }
    }

    private BotStatus Convert(BotMessage bot) => new(
        bot.Number,
        Enum.TryParse<BotSkill>(bot.Skill, out var skill) ? skill : BotSkill.Normal,
        FindCharacter(bot.Character),
        FindCharacter(bot.NextCharacter),
        bot.State switch
        {
            "Queued" => BotState.Queued,
            "Joining" => BotState.Joining,
            "Searching" => BotState.Searching,
            "Lobby" => BotState.InLobby,
            "Loading" => BotState.Loading,
            "Match" => BotState.Playing,
            "Left" => BotState.Left,
            _ => BotState.Failed
        },
        Enum.TryParse<BotProblem>(bot.Problem, out var problem) ? problem : BotProblem.Unexpected);

    private BotCharacter FindCharacter(string id) => Characters.FirstOrDefault(character => character.Id == id) ?? new BotCharacter(id, id, false);

    private sealed record Message(string? Type, int Protocol, bool PublicMatches, int MaxBots, BotCharacter[]? Characters, string[]? Skills, BotMessage[]? Bots, int Id, string? Error);

    private sealed record BotMessage(int Number, string Skill, string Character, string NextCharacter, string State, string Problem);

    [JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
    [JsonSerializable(typeof(Message))]
    private sealed partial class BotJsonContext : JsonSerializerContext;
}
