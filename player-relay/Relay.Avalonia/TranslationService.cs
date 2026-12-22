namespace ReVerse.Relay.Desktop;

public sealed class TranslationService : ILocalizationService
{
    public TranslationService()
    {
        Language = Language.OfSystem;
        Current = Translation.Load(Language.Code);
    }

    public Language Language { get; private set; }
    public Translation Current { get; private set; }
    public event EventHandler? LanguageChanged;

    public bool SetLanguage(string? code)
    {
        if (Language.Find(code) is not { } language)
            return false;
        if (language == Language)
            return true;

        Current = Translation.Load(language.Code);
        Language = language;
        LanguageChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }
}
