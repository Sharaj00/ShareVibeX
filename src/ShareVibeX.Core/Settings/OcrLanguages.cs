namespace ShareVibeX.Core.Settings;

public sealed record OcrLanguageChoice(string Id, string Name, bool UsesCyrillicModel = false)
{
    public override string ToString() => Loc.T(Name);
}

public static class OcrLanguages
{
    public const string Multilingual = "multilingual";
    public const string Russian = "ru";
    // Canonical language routes from RapidOCR v3.10.0, with aliases deduplicated.
    public static IReadOnlyList<OcrLanguageChoice> Supported { get; } = Array.AsReadOnly<OcrLanguageChoice>(
    [
        new(Multilingual, "Multilingual (Latin / Chinese / Japanese)"),
        new(Russian, "Russian", true), new("en", "English"),
        new("ch", "Chinese (Simplified)"), new("chinese_cht", "Chinese (Traditional)"), new("japan", "Japanese"),
        new("af", "Afrikaans"), new("sq", "Albanian"), new("az", "Azerbaijani (Latin)"), new("eu", "Basque"),
        new("bs", "Bosnian (Latin)"), new("ca", "Catalan"), new("hr", "Croatian"), new("cs", "Czech"),
        new("da", "Danish"), new("nl", "Dutch"), new("et", "Estonian"), new("fi", "Finnish"), new("fr", "French"),
        new("gl", "Galician"), new("de", "German"), new("hu", "Hungarian"), new("is", "Icelandic"),
        new("id", "Indonesian"), new("ga", "Irish"), new("it", "Italian"), new("ku", "Kurdish (Latin)"),
        new("la", "Latin"), new("lv", "Latvian"), new("lt", "Lithuanian"), new("lb", "Luxembourgish"),
        new("ms", "Malay"), new("mt", "Maltese"), new("mi", "Maori"), new("no", "Norwegian"), new("oc", "Occitan"),
        new("pl", "Polish"), new("pt", "Portuguese"), new("qu", "Quechua"), new("ro", "Romanian"),
        new("rm", "Romansh"), new("rs_latin", "Serbian (Latin)"), new("sk", "Slovak"), new("sl", "Slovenian"),
        new("es", "Spanish"), new("sw", "Swahili"), new("sv", "Swedish"), new("tl", "Tagalog"), new("tr", "Turkish"),
        new("uz", "Uzbek (Latin)"), new("vi", "Vietnamese"), new("cy", "Welsh")
    ]);

    public static OcrLanguageChoice Get(string id) => Supported.FirstOrDefault(language => language.Id == id)
        ?? throw new ArgumentException(Loc.T("Unsupported OCR language."));
}
