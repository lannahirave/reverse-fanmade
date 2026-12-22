using System.Globalization;
using System.Text;

namespace ReVerse.Relay.Desktop;

public sealed record Language(string Code, string Name, string EnglishName, bool RightToLeft = false, string Keywords = "")
{
    private readonly string[] words = Fold($"{Name} {EnglishName} {Keywords} {Code}").Split([' ', '(', ')', '-'], StringSplitOptions.RemoveEmptyEntries);

    public bool HasCapitals => Name.Any(char.IsUpper);

    public static IReadOnlyList<Language> All { get; } =
    [
        new("en", "English", "English"),
        new("af", "Afrikaans", "Afrikaans"),
        new("am", "አማርኛ", "Amharic"),
        new("ar", "العربية", "Arabic", RightToLeft: true, Keywords: "Arabiya"),
        new("hy", "Հայերեն", "Armenian", Keywords: "Hayeren"),
        new("az", "Azərbaycanca", "Azerbaijani"),
        new("bn", "বাংলা", "Bengali", Keywords: "Bangla"),
        new("bs", "Bosanski", "Bosnian"),
        new("bg", "Български", "Bulgarian"),
        new("my", "မြန်မာဘာသာ", "Burmese", Keywords: "Myanmar"),
        new("zh", "简体中文", "Chinese (Simplified)", Keywords: "Mandarin Putonghua Zhongwen"),
        new("zh-hant", "繁體中文", "Chinese (Traditional)", Keywords: "Mandarin Cantonese Zhongwen Taiwan Hong Kong"),
        new("hr", "Hrvatski", "Croatian"),
        new("cs", "Čeština", "Czech"),
        new("da", "Dansk", "Danish"),
        new("nl", "Nederlands", "Dutch", Keywords: "Flemish"),
        new("et", "Eesti", "Estonian"),
        new("fil", "Filipino", "Filipino", Keywords: "Tagalog Pilipino"),
        new("fi", "Suomi", "Finnish"),
        new("fr", "Français", "French"),
        new("ka", "ქართული", "Georgian", Keywords: "Kartuli"),
        new("de", "Deutsch", "German"),
        new("el", "Ελληνικά", "Greek", Keywords: "Ellinika"),
        new("gu", "ગુજરાતી", "Gujarati"),
        new("ha", "Hausa", "Hausa"),
        new("he", "עברית", "Hebrew", RightToLeft: true, Keywords: "Ivrit"),
        new("hi", "हिन्दी", "Hindi", Keywords: "Hindustani"),
        new("hu", "Magyar", "Hungarian"),
        new("is", "Íslenska", "Icelandic"),
        new("id", "Bahasa Indonesia", "Indonesian"),
        new("ga", "Gaeilge", "Irish", Keywords: "Gaelic"),
        new("it", "Italiano", "Italian"),
        new("ja", "日本語", "Japanese", Keywords: "Nihongo"),
        new("kn", "ಕನ್ನಡ", "Kannada"),
        new("kk", "Қазақша", "Kazakh"),
        new("km", "ខ្មែរ", "Khmer", Keywords: "Cambodian"),
        new("ko", "한국어", "Korean", Keywords: "Hangul"),
        new("ku", "Kurdî", "Kurdish (Kurmanji)", Keywords: "Kurmanci"),
        new("ky", "Кыргызча", "Kyrgyz", Keywords: "Kirghiz"),
        new("lo", "ລາວ", "Lao"),
        new("lv", "Latviešu", "Latvian"),
        new("lt", "Lietuvių", "Lithuanian"),
        new("mk", "Македонски", "Macedonian"),
        new("ms", "Bahasa Melayu", "Malay"),
        new("ml", "മലയാളം", "Malayalam"),
        new("mt", "Malti", "Maltese"),
        new("mr", "मराठी", "Marathi"),
        new("mn", "Монгол", "Mongolian"),
        new("ne", "नेपाली", "Nepali"),
        new("no", "Norsk", "Norwegian", Keywords: "Bokmål Nynorsk"),
        new("or", "ଓଡ଼ିଆ", "Odia", Keywords: "Oriya"),
        new("ps", "پښتو", "Pashto", RightToLeft: true, Keywords: "Pushto"),
        new("fa", "فارسی", "Persian", RightToLeft: true, Keywords: "Farsi Dari"),
        new("pl", "Polski", "Polish"),
        new("pt", "Português (Brasil)", "Portuguese (Brazil)", Keywords: "Portugal"),
        new("pa", "ਪੰਜਾਬੀ", "Punjabi", Keywords: "Panjabi Gurmukhi"),
        new("ro", "Română", "Romanian", Keywords: "Moldovan"),
        new("ru", "Русский", "Russian", Keywords: "Russkiy"),
        new("sr", "Српски", "Serbian"),
        new("si", "සිංහල", "Sinhala", Keywords: "Sinhalese"),
        new("sk", "Slovenčina", "Slovak"),
        new("sl", "Slovenščina", "Slovenian"),
        new("es-419", "Español (Latinoamérica)", "Spanish (Latin America)", Keywords: "Mexico Argentina"),
        new("es", "Español (España)", "Spanish (Spain)", Keywords: "Castellano Castilian"),
        new("sw", "Kiswahili", "Swahili"),
        new("sv", "Svenska", "Swedish"),
        new("tg", "Тоҷикӣ", "Tajik"),
        new("ta", "தமிழ்", "Tamil"),
        new("te", "తెలుగు", "Telugu"),
        new("th", "ไทย", "Thai", Keywords: "Phasa Thai"),
        new("tr", "Türkçe", "Turkish"),
        new("tk", "Türkmençe", "Turkmen"),
        new("uk", "Українська", "Ukrainian", Keywords: "Ukrainska"),
        new("ur", "اردو", "Urdu", RightToLeft: true),
        new("uz", "Oʻzbekcha", "Uzbek"),
        new("vi", "Tiếng Việt", "Vietnamese")
    ];

    public static Language OfSystem => Find(CultureInfo.CurrentUICulture.Name) ?? All[0];

    public static Language? Find(string? tag)
    {
        var parts = (tag ?? "").Trim().ToLowerInvariant().Split('-', '_');
        var code = parts[0] switch
        {
            "zh" when parts.Contains("hant") || !parts.Contains("hans") && parts.Any(part => part is "tw" or "hk" or "mo") => "zh-hant",
            "es" when parts.Length > 1 && !parts.Skip(1).Contains("es") => "es-419",
            "ku" or "pa" when parts.Contains("arab") => "",
            "nb" or "nn" => "no",
            "tl" => "fil",
            "prs" => "fa",
            "iw" => "he",
            var other => other
        };
        return All.FirstOrDefault(language => language.Code == code);
    }

    public static IReadOnlyList<Language> Search(string? text)
    {
        var wanted = Fold(text ?? "").Split([' ', '(', ')', '-'], StringSplitOptions.RemoveEmptyEntries);
        var starting = All.Where(language => wanted.All(part => language.words.Any(word => word.StartsWith(part, StringComparison.Ordinal)))).ToArray();
        return starting.Length > 0
            ? starting
            : All.Where(language => wanted.All(part => language.words.Any(word => word.Contains(part, StringComparison.Ordinal)))).ToArray();
    }

    private static string Fold(string text)
    {
        var folded = new StringBuilder(text.Length);
        foreach (var character in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) is UnicodeCategory.NonSpacingMark or UnicodeCategory.ModifierLetter
                || character is '\'' or '\u2018' or '\u2019')
                continue;
            folded.Append(char.ToLowerInvariant(character) switch
            {
                'ı' => 'i',
                'ł' => 'l',
                'đ' => 'd',
                'ø' => 'o',
                'ə' => 'e',
                var other => other
            });
        }
        return folded.ToString().Normalize(NormalizationForm.FormC);
    }
}
