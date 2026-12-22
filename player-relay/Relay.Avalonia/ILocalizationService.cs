namespace ReVerse.Relay.Desktop;

public interface ILocalizationService
{
    Language Language { get; }
    Translation Current { get; }
    event EventHandler? LanguageChanged;
    bool SetLanguage(string? code);
}
