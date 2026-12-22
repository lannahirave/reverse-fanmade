using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace ReVerse.Relay.Desktop;

public sealed partial class LanguagePicker : UserControl
{
    private const int PageSize = 9;
    private Language current = Language.All[0];

    public LanguagePicker()
    {
        InitializeComponent();
        SearchEntry.AddHandler(KeyDownEvent, OnSearchKeyDown, RoutingStrategies.Tunnel);
    }

    public event Action<Language>? LanguagePicked;

    public void ApplyLanguage(Language language, Translation text)
    {
        current = language;
        CurrentText.Text = language.Name;
        SearchEntry.PlaceholderText = text.LanguageSearchPlaceholder;
        EmptyText.Text = text.LanguageSearchEmpty;
        Panel.FlowDirection = language.RightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        ToolTip.SetTip(OpenButton, text.LanguageSelectorTooltip);
        AutomationProperties.SetName(OpenButton, $"{text.LanguageSelectorTooltip} {language.Name}");
        AutomationProperties.SetName(SearchEntry, text.LanguageSearchPlaceholder);
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        SearchEntry.Text = "";
        ShowLanguages();
        SearchEntry.Focus();
    }

    private void OnSearchChanged(object? sender, TextChangedEventArgs e) => ShowLanguages();

    private void ShowLanguages()
    {
        var searching = !string.IsNullOrWhiteSpace(SearchEntry.Text);
        var found = Language.Search(SearchEntry.Text);
        LanguageList.ItemsSource = found;
        EmptyText.IsVisible = found.Count == 0;
        ClearButton.IsVisible = searching;
        Highlight(searching ? found.FirstOrDefault() : current);
    }

    private void Highlight(Language? language)
    {
        LanguageList.SelectedItem = language;
        if (language is not null)
            LanguageList.ScrollIntoView(language);
    }

    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down:
                Move(1);
                break;
            case Key.Up:
                Move(-1);
                break;
            case Key.PageDown:
                Move(PageSize);
                break;
            case Key.PageUp:
                Move(-PageSize);
                break;
            case Key.Enter:
                Pick(LanguageList.SelectedItem as Language);
                break;
            case Key.Escape when !string.IsNullOrEmpty(SearchEntry.Text):
                SearchEntry.Text = "";
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private void Move(int rows)
    {
        if (LanguageList.ItemCount > 0)
            Highlight(LanguageList.Items[Math.Clamp(LanguageList.SelectedIndex + rows, 0, LanguageList.ItemCount - 1)] as Language);
    }

    private void OnClearClicked(object? sender, RoutedEventArgs e)
    {
        SearchEntry.Text = "";
        SearchEntry.Focus();
    }

    private void OnListTapped(object? sender, TappedEventArgs e)
    {
        if ((e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext is Language language)
            Pick(language);
    }

    private void Pick(Language? language)
    {
        if (language is null)
            return;
        OpenButton.Flyout?.Hide();
        LanguagePicked?.Invoke(language);
    }
}
