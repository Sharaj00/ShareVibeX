using ShareVibeX.Core.Settings;

namespace ShareVibeX.Core.Tests;

public sealed class OcrSettingsTests
{
    [Fact]
    public async Task OcrOptionsRoundTripWithoutChangingLegacyDefaults()
    {
        var root = Path.Combine(Path.GetTempPath(), "ShareVibeX-ocr-tests", Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            var path = Path.Combine(root, "settings.json");
            const string legacy = "{\"SchemaVersion\":2}";
            await File.WriteAllTextAsync(path, legacy);
            var store = new PortableSettingsStore(root);
            Assert.Equal(new OcrOptions(), (await store.LoadAsync()).OcrDefaults);
            Assert.Equal(legacy, await File.ReadAllTextAsync(path));
            var settings = new AppSettings { Ocr = new() { ModelDirectory = "ocr/日本語", Language = OcrLanguages.Russian, MinimumConfidence = 0.85, PreserveLineBreaks = false, DetectOrientation = false } };
            await store.SaveAsync(settings);
            Assert.Equal(settings.Ocr, (await store.LoadAsync()).Ocr);
        }
        finally { Directory.Delete(root, true); }
    }

    [Theory]
    [InlineData("unsupported")] [InlineData("")] [InlineData(null)]
    public void UnknownLanguagesAreRejected(string? language) =>
        Assert.Throws<ArgumentException>(() => new OcrOptions { Language = language! }.Validate());

    [Fact]
    public void SupportedLanguagesHaveUniqueRoutesAndPreserveMultilingualLegacyDefault()
    {
        Assert.Equal(OcrLanguages.Multilingual, new OcrOptions().Language);
        Assert.Equal(OcrLanguages.Supported.Count, OcrLanguages.Supported.Select(language => language.Id).Distinct().Count());
        Assert.True(OcrLanguages.Get(OcrLanguages.Russian).UsesCyrillicModel);
        Assert.False(OcrLanguages.Get("en").UsesCyrillicModel);
        foreach(var language in OcrLanguages.Supported)new OcrOptions { Language=language.Id }.Validate();
    }

    [Theory]
    [InlineData(-0.1)] [InlineData(1.1)] [InlineData(double.NaN)] [InlineData(double.PositiveInfinity)]
    public async Task InvalidConfidenceCannotOverwriteSettings(double value)
    {
        var root = Path.Combine(Path.GetTempPath(), "ShareVibeX-ocr-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var store = new PortableSettingsStore(root);
            await store.SaveAsync(new AppSettings());
            var before = await File.ReadAllTextAsync(store.SettingsPath);
            await Assert.ThrowsAsync<InvalidDataException>(() => store.SaveAsync(new() { Ocr = new() { MinimumConfidence = value } }));
            Assert.Equal(before, await File.ReadAllTextAsync(store.SettingsPath));
        }
        finally { Directory.Delete(root, true); }
    }
}
