using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;

namespace ReVerse.Relay.Desktop;

public sealed partial class BotsView : UserControl
{
    private static readonly IBrush WorkingBrush = new SolidColorBrush(Color.Parse("#C98F43"));
    private static readonly IBrush RunningBrush = new SolidColorBrush(Color.Parse("#94A978"));
    private static readonly IBrush ErrorBrush = new SolidColorBrush(Color.Parse("#C7212B"));
    private static readonly IBrush StoppedBrush = new SolidColorBrush(Color.Parse("#5E5751"));
    private static readonly IBrush HelperBrush = new SolidColorBrush(Color.Parse("#8B8278"));
    private static readonly IBrush ErrorTextBrush = new SolidColorBrush(Color.Parse("#F08A90"));
    private const int AllBots = 0;
    private readonly ObservableCollection<BotRow> rows = [];
    private readonly HashSet<int> leaving = [];
    private readonly bool ready;
    private IReadOnlyList<CharacterOption> characters = [];
    private int? removal;
    private Translation text = Translation.Load("en");
    private IBotHost? host;
    private Exception? error;
    private bool working;
    private bool removingAll;
    private BotAvailability availability;

    public BotsView()
    {
        InitializeComponent();
        BotList.ItemsSource = rows;
        ready = true;
        ApplyLanguage(text);
    }

    public event EventHandler? Changed;

    public event EventHandler? ConnectRequested;

    public BotAvailability Availability
    {
        get => availability;
        set
        {
            availability = value;
            Render();
        }
    }

    public Func<Exception, string> DescribeError { get; set; } = exception => exception.Message;

    public IReadOnlyList<BotStatus> Statuses => host?.Bots ?? [];

    public IBotHost? Host
    {
        get => host;
        set
        {
            if (host is not null)
                host.Changed -= OnHostChanged;
            host = value;
            if (host is not null)
                host.Changed += OnHostChanged;
            rows.Clear();
            error = null;
            SetCharacters(host?.Characters ?? []);
            SetSkills(host?.Skills ?? Enum.GetValues<BotSkill>());
            Render();
        }
    }

    public void ApplyLanguage(Translation translation)
    {
        text = translation;
        TitleText.Text = text.BotsTitle;
        DescriptionText.Text = text.BotsDescription;
        LobbyOption.Content = text.BotPrivateLobby;
        PublicOption.Content = text.BotPublicMatches;
        PublicNoteText.Text = text.BotPublicNote;
        PasscodeLabelText.Text = text.BotPasscodeLabel;
        PasscodeEntry.PlaceholderText = text.BotPasscodePlaceholder;
        ToolTip.SetTip(PasscodeHelp, text.BotPasscodeTooltip);
        CountLabelText.Text = text.BotCountLabel;
        SkillLabelText.Text = text.BotSkillLabel;
        EasyOption.Content = text.BotSkillEasy;
        NormalOption.Content = text.BotSkillNormal;
        HardOption.Content = text.BotSkillHard;
        ExpertOption.Content = text.BotSkillExpert;
        NightmareOption.Content = text.BotSkillNightmare;
        CharactersLabelText.Text = text.BotCharactersLabel;
        ToolTip.SetTip(CharactersHelp, text.BotCharactersTooltip);
        TestedText.Text = text.BotCharactersTested;
        UntestedText.Text = text.BotCharactersUntested;
        LabelCharacters();
        AddButton.Content = text.AddBotsButton;
        RemoveButton.Content = text.RemoveBotsButton;
        CancelRemoveButton.Content = text.CancelButton;
        EmptyText.Text = text.BotsEmpty;
        CheckAgainButton.Content = text.CheckAgainButton;
        Render();
    }

    private void OnHostChanged() => Dispatcher.UIThread.Post(Render);

    private void SetCharacters(IReadOnlyList<BotCharacter> available)
    {
        characters = available.Select(character => new CharacterOption(character)).ToArray();
        foreach (var option in characters)
            option.SelectionChanged += Render;
        TestedList.ItemsSource = characters.Where(option => option.Tested).ToArray();
        UntestedList.ItemsSource = characters.Where(option => !option.Tested).ToArray();
        UntestedSection.IsVisible = characters.Any(option => !option.Tested);
        LabelCharacters();
    }

    private void SetSkills(IReadOnlyList<BotSkill> available)
    {
        var options = new[] { (BotSkill.Easy, EasyOption), (BotSkill.Normal, NormalOption), (BotSkill.Hard, HardOption), (BotSkill.Expert, ExpertOption), (BotSkill.Nightmare, NightmareOption) };
        foreach (var (skill, option) in options)
        {
            option.IsVisible = available.Contains(skill);
            SkillGroup.ColumnDefinitions[Grid.GetColumn(option)].Width = new GridLength(option.IsVisible ? 1 : 0, GridUnitType.Star);
        }
        if (options.Any(entry => entry.Item2 is { IsVisible: true, IsChecked: true }))
            return;
        options.First(entry => entry.Item2.IsVisible).Item2.IsChecked = true;
    }

    private void LabelCharacters()
    {
        foreach (var option in characters)
            option.Note = option.Tested ? "" : text.BotUntestedNote;
    }

    private void Render()
    {
        if (!ready)
            return;
        var bots = Statuses;
        var inLobby = bots.Any(bot => bot.Active);
        var room = host is null ? 0 : inLobby ? host.MaxBots - bots.Count : host.MaxBots;
        var editable = room > 0 && !working;
        ModeGroup.IsVisible = host?.PublicMatches == true;
        ModeGroup.IsEnabled = editable && !inLobby;
        PasscodeSection.IsVisible = !IsPublic;
        PublicNoteText.IsVisible = IsPublic;
        PasscodeEntry.IsEnabled = editable && !inLobby;
        CountEntry.IsEnabled = editable;
        CountEntry.Maximum = Math.Max(1, room);
        if (CountEntry.Value > CountEntry.Maximum)
            CountEntry.Value = CountEntry.Maximum;
        SkillGroup.IsEnabled = editable;
        CharacterExpander.IsEnabled = editable;
        CharacterPanel.IsEnabled = editable;
        CharacterSection.IsVisible = characters.Count > 0;
        RenderCharacters();
        AddButton.IsEnabled = editable && (IsPublic || Passcode.Length >= 4) && SelectedCharacters.Count > 0;
        RemoveButton.IsEnabled = bots.Count > 0 && !working;
        RenderConfirmation(bots);
        RenderNotice(bots);
        EmptyText.IsVisible = bots.Count == 0;
        RenderRows(bots);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void RenderCharacters()
    {
        var selected = characters.Where(option => option.IsSelected).ToArray();
        CharacterSummaryText.Text = selected.Length == 0 ? text.BotCharactersNone : string.Join(", ", selected.Select(option => option.Name));
        CharacterCountText.Text = $"{selected.Length}/{characters.Count}";
        SelectionButton.Content = selected.Length == 0 ? text.BotSelectAll : text.BotClearSelection;
    }

    private void RenderConfirmation(IReadOnlyList<BotStatus> bots)
    {
        if (working || !bots.Any(bot => (removal == AllBots || removal == bot.Number) && !leaving.Contains(bot.Number)))
            removal = null;
        ConfirmPanel.IsVisible = removal is not null;
        ConfirmText.Text = removal is > AllBots ? Format(text.BotRemoveWarningFormat, removal) : text.BotsRemoveWarning;
        ConfirmRemoveButton.Content = removal is > AllBots ? text.RemoveButton : text.RemoveBotsButton;
    }

    private void RenderNotice(IReadOnlyList<BotStatus> bots)
    {
        var problem = error is not null ? DescribeError(error)
            : bots.Any(bot => bot.Problem == BotProblem.WrongApiKey) ? text.BotsWrongApiKey
            : bots.Any(bot => bot.Problem == BotProblem.ServerUnreachable) ? text.BotsServerUnreachable
            : bots.Any(bot => bot.Problem == BotProblem.NoPublicBots) ? text.BotsNoPublicMatches
            : null;
        NoticeText.Text = host is null ? AvailabilityText() : problem;
        NoticeText.Foreground = host is null ? HelperBrush : ErrorTextBrush;
        CheckAgainButton.IsVisible = host is null && availability != BotAvailability.Connecting;
        NoticeText.IsVisible = !string.IsNullOrEmpty(NoticeText.Text);
    }

    private string AvailabilityText() => availability switch
    {
        BotAvailability.Connecting or BotAvailability.Connected => text.BotsConnecting,
        BotAvailability.Incompatible => Format(text.BotsIncompatibleFormat, ProcessBotHost.ProgramName),
        BotAvailability.Stopped => Format(text.BotsStoppedFormat, ProcessBotHost.ProgramName),
        _ => Format(text.BotsMissingFormat, ProcessBotHost.ProgramName)
    };

    private void OnCheckAgainClicked(object? sender, RoutedEventArgs e) => ConnectRequested?.Invoke(this, EventArgs.Empty);

    private void RenderRows(IReadOnlyList<BotStatus> bots)
    {
        for (var index = rows.Count - 1; index >= 0; index--)
        {
            var number = rows[index].Number;
            if (bots.All(bot => bot.Number != number))
                rows.RemoveAt(index);
        }
        foreach (var bot in bots)
        {
            var row = rows.FirstOrDefault(existing => existing.Number == bot.Number);
            if (row is not null)
            {
                UpdateRow(row, bot);
                continue;
            }
            row = new BotRow(bot.Number, characters, OnCharacterChosen);
            UpdateRow(row, bot);
            rows.Insert(rows.Count(existing => existing.Number < bot.Number), row);
        }
    }

    private void UpdateRow(BotRow row, BotStatus bot)
    {
        var isLeaving = removingAll || leaving.Contains(bot.Number);
        row.Update($"{Format(text.BotNameFormat, bot.Number)} · {SkillOf(bot.Skill)}",
            isLeaving ? text.BotLeaving : StateOf(bot),
            text.RemoveBotTooltip,
            isLeaving ? WorkingBrush : BrushOf(bot.State),
            bot.NextCharacter.Id,
            bot.Active && !isLeaving,
            !isLeaving && !working);
    }

    private static string Format(string format, params object?[] values) => string.Format(CultureInfo.InvariantCulture, format, values);

    private bool IsPublic => host?.PublicMatches == true && PublicOption.IsChecked == true;

    private string Passcode => PasscodeEntry.Text?.Trim() ?? "";

    private IReadOnlyList<string> SelectedCharacters => characters.Where(option => option.IsSelected).Select(option => option.Id).ToArray();

    private BotSkill SelectedSkill => EasyOption.IsChecked == true ? BotSkill.Easy
        : HardOption.IsChecked == true ? BotSkill.Hard
        : ExpertOption.IsChecked == true ? BotSkill.Expert
        : NightmareOption.IsChecked == true ? BotSkill.Nightmare
        : BotSkill.Normal;

    private string SkillOf(BotSkill skill) => skill switch
    {
        BotSkill.Easy => text.BotSkillEasy,
        BotSkill.Hard => text.BotSkillHard,
        BotSkill.Expert => text.BotSkillExpert,
        BotSkill.Nightmare => text.BotSkillNightmare,
        _ => text.BotSkillNormal
    };

    private string StateOf(BotStatus bot)
    {
        var state = bot.State switch
        {
            BotState.Queued => text.BotQueued,
            BotState.Searching => text.BotSearching,
            BotState.InLobby => text.BotInLobby,
            BotState.Loading => text.BotLoading,
            BotState.Playing => text.BotPlaying,
            BotState.Left => bot.Problem == BotProblem.HostLeft ? text.BotHostLeft : text.BotLeft,
            BotState.Failed => ProblemOf(bot.Problem),
            _ => text.BotJoining
        };
        return bot.InMatch && bot.Character.Id != bot.NextCharacter.Id
            ? $"{state}: {Format(text.BotNextCharacterFormat, bot.Character.Name, bot.NextCharacter.Name)}"
            : state;
    }

    private string ProblemOf(BotProblem problem) => problem switch
    {
        BotProblem.HostLeft => text.BotHostLeft,
        BotProblem.WrongPasscode => text.BotWrongPasscode,
        BotProblem.LobbyFull => text.BotLobbyFull,
        BotProblem.HostNotReady => text.BotHostNotReady,
        BotProblem.NotAccepted => text.BotNotAccepted,
        BotProblem.ConnectionLost => text.BotConnectionLost,
        _ => text.BotFailed
    };

    private static IBrush BrushOf(BotState state) => state switch
    {
        BotState.Searching or BotState.InLobby or BotState.Loading or BotState.Playing => RunningBrush,
        BotState.Failed => ErrorBrush,
        BotState.Queued or BotState.Left => StoppedBrush,
        _ => WorkingBrush
    };

    private void OnModeChanged(object? sender, RoutedEventArgs e) => Render();

    private void OnPasscodeChanged(object? sender, TextChangedEventArgs e) => Render();

    private void OnCharacterExpanderChanged(object? sender, RoutedEventArgs e) => CharacterPanel.IsVisible = CharacterExpander.IsChecked == true;

    private void OnSelectionClicked(object? sender, RoutedEventArgs e)
    {
        var select = SelectedCharacters.Count == 0;
        foreach (var option in characters)
            option.IsSelected = select && option.Tested;
    }

    private void OnCharacterChosen(int number, string characterId) => host?.SetCharacter(number, characterId);

    private async void OnAddClicked(object? sender, RoutedEventArgs e)
    {
        if (host is { } current)
            await RunAsync(() => current.AddAsync(new BotRequest(IsPublic ? null : Passcode, decimal.ToInt32(CountEntry.Value ?? 1), SelectedSkill, SelectedCharacters)));
    }

    private async void OnRemoveClicked(object? sender, RoutedEventArgs e)
    {
        if (Statuses.Any(bot => bot.InMatch))
            AskRemoval(AllBots);
        else
            await RemoveAllAsync();
    }

    private async void OnRemoveBotClicked(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not BotRow row)
            return;
        if (Statuses.Any(bot => bot.Number == row.Number && bot.InMatch))
            AskRemoval(row.Number);
        else
            await RemoveAsync(row.Number);
    }

    private void AskRemoval(int number)
    {
        removal = number;
        Render();
        UpdateLayout();
        ConfirmPanel.BringIntoView(new Rect(ConfirmPanel.Bounds.Size).Inflate(12));
    }

    private async void OnConfirmRemoveClicked(object? sender, RoutedEventArgs e)
    {
        if (removal is not { } number)
            return;
        removal = null;
        if (number == AllBots)
            await RemoveAllAsync();
        else
            await RemoveAsync(number);
    }

    private void OnCancelRemoveClicked(object? sender, RoutedEventArgs e)
    {
        removal = null;
        Render();
    }

    private async Task RemoveAllAsync()
    {
        if (host is not { } current)
            return;
        removingAll = true;
        await RunAsync(async () =>
        {
            try
            {
                await current.RemoveAllAsync();
            }
            finally
            {
                removingAll = false;
            }
        });
    }

    private async Task RemoveAsync(int number)
    {
        if (host is not { } current || !leaving.Add(number))
            return;
        error = null;
        Render();
        try
        {
            await current.RemoveAsync(number);
        }
        catch (Exception exception)
        {
            error = exception;
        }
        finally
        {
            leaving.Remove(number);
            Render();
        }
    }

    private async Task RunAsync(Func<Task> action)
    {
        working = true;
        error = null;
        Render();
        try
        {
            await action();
        }
        catch (Exception exception)
        {
            error = exception;
        }
        finally
        {
            working = false;
            Render();
        }
    }
}
