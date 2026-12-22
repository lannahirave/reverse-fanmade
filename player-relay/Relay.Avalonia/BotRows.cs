using System.ComponentModel;
using System.Runtime.CompilerServices;
using Avalonia.Media;

namespace ReVerse.Relay.Desktop;

public abstract class ObservableItem : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        return true;
    }
}

public sealed class CharacterOption(BotCharacter character) : ObservableItem
{
    private bool isSelected = character.Tested;
    private string note = "";

    public string Id => character.Id;
    public string Name => character.Name;
    public bool Tested => character.Tested;

    public bool IsSelected
    {
        get => isSelected;
        set
        {
            if (Set(ref isSelected, value))
                SelectionChanged?.Invoke();
        }
    }

    public string Note
    {
        get => note;
        set => Set(ref note, value);
    }

    public event Action? SelectionChanged;

    public override string ToString() => Name;
}

public sealed class BotRow(int number, IReadOnlyList<CharacterOption> characters, Action<int, string> choose) : ObservableItem
{
    private string name = "";
    private string state = "";
    private string removeTip = "";
    private IBrush? brush;
    private CharacterOption? choice;
    private bool canChoose;
    private bool canRemove;
    private bool updating;

    public int Number => number;
    public IReadOnlyList<CharacterOption> Characters => characters;
    public string Name { get => name; private set => Set(ref name, value); }
    public string State { get => state; private set => Set(ref state, value); }
    public string RemoveTip { get => removeTip; private set => Set(ref removeTip, value); }
    public IBrush? Brush { get => brush; private set => Set(ref brush, value); }
    public bool CanChoose { get => canChoose; private set => Set(ref canChoose, value); }
    public bool CanRemove { get => canRemove; private set => Set(ref canRemove, value); }

    public CharacterOption? Choice
    {
        get => choice;
        set
        {
            if (value is not null && Set(ref choice, value) && !updating)
                choose(number, value.Id);
        }
    }

    public void Update(string newName, string newState, string newRemoveTip, IBrush newBrush, string characterId, bool choosable, bool removable)
    {
        updating = true;
        Name = newName;
        State = newState;
        RemoveTip = newRemoveTip;
        Brush = newBrush;
        CanChoose = choosable;
        CanRemove = removable;
        Choice = characters.FirstOrDefault(option => option.Id == characterId);
        updating = false;
    }
}
