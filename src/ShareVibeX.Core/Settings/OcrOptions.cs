namespace ShareVibeX.Core.Settings;

public sealed record OcrOptions
{
    public string? ModelDirectory { get; init; }
    public string Language { get; init; } = OcrLanguages.Multilingual;
    public double MinimumConfidence { get; init; } = 0.5;
    public bool PreserveLineBreaks { get; init; } = true;
    public bool DetectOrientation { get; init; } = true;

    public void Validate()
    {
        _ = OcrLanguages.Get(Language);
        if (!double.IsFinite(MinimumConfidence) || MinimumConfidence is < 0 or > 1)
            throw new ArgumentException(Loc.T("OCR confidence must be between 0 and 1."));
    }
}
