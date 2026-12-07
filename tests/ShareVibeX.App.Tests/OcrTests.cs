using System.Net;
using System.Security.Cryptography;
using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using ShareVibeX.App.Capture;
using ShareVibeX.App.Ocr;
using ShareVibeX.App.Views;
using ShareVibeX.Core.Capture;
using ShareVibeX.Core.Platform;
using ShareVibeX.Core.Settings;

namespace ShareVibeX.App.Tests;

public sealed class OcrServiceTests
{
    [Fact]
    public void RussianRequiresItsOwnRecognizerAndDictionaryWithSharedDetector()
    {
        var multilingual=OcrService.RequiredArtifacts(new());
        var russian=OcrService.RequiredArtifacts(new(){Language=OcrLanguages.Russian});
        Assert.Equal(multilingual[0],russian[0]);Assert.Equal(multilingual[2],russian[2]);
        Assert.NotEqual(multilingual[1],russian[1]);Assert.NotEqual(multilingual[3],russian[3]);
        var root=Path.Combine(Path.GetTempPath(),"ShareVibeX-ocr-tests",Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            foreach(var file in multilingual)File.WriteAllText(Path.Combine(root,file.Name),"fixture");
            Assert.True(OcrService.IsInstalled(new(){ModelDirectory=root}));
            Assert.False(OcrService.IsInstalled(new(){ModelDirectory=root,Language=OcrLanguages.Russian}));
            foreach(var file in russian)File.WriteAllText(Path.Combine(root,file.Name),"fixture");
            Assert.True(OcrService.IsInstalled(new(){ModelDirectory=root,Language=OcrLanguages.Russian}));
        }
        finally{Directory.Delete(root,true);}
    }
    [Theory]
    [InlineData(true)] [InlineData(false)]
    public void TextFormattingPreservesUnicodeAndSkipsEmptyLines(bool preserve)
    {
        Assert.Equal(preserve ? "日本語" + Environment.NewLine + "Hello world" : "日本語 Hello world",
            OcrService.FormatText([" 日本語 ", "", "  ", "Hello world"], preserve));
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task InstallerVerifiesAllFilesBeforeReplacingExistingModels(bool corrupt)
    {
        var root = Path.Combine(Path.GetTempPath(), "ShareVibeX-ocr-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var old = Path.Combine(root, "model.onnx");
        await File.WriteAllTextAsync(old, "old model");
        var bytes = Encoding.UTF8.GetBytes("new model");
        var artifacts = new[]
        {
            new OcrService.Artifact("model.onnx", "model", Convert.ToHexString(SHA256.HashData(bytes))),
            new OcrService.Artifact("dictionary.txt", "dictionary", corrupt ? new string('0', 64) : Convert.ToHexString(SHA256.HashData(bytes)))
        };
        using var client = new HttpClient(new Download(bytes));
        try
        {
            var service = new OcrService();
            if (corrupt)
            {
                await Assert.ThrowsAsync<InvalidDataException>(() => service.InstallAsync(root, client, artifacts, default));
                Assert.Equal("old model", await File.ReadAllTextAsync(old));
                Assert.False(File.Exists(Path.Combine(root, "dictionary.txt")));
            }
            else
            {
                await service.InstallAsync(root, client, artifacts, default);
                Assert.Equal("new model", await File.ReadAllTextAsync(old));
                Assert.Equal(bytes, await File.ReadAllBytesAsync(Path.Combine(root, "dictionary.txt")));
            }
            Assert.Empty(Directory.GetDirectories(root));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task OcrModeUsesFreshCaptureAndRejectsScreenshotExport()
    {
        var layout = DesktopLayout.FromMonitors([new("test", new(0, 0, 2, 1), 1)]);
        var count = 0;
        var mode = new CaptureModeSession(layout, _ =>
        {
            count++;
            return Task.FromResult(new DesktopSnapshot(layout.Bounds, layout.Monitors, new(2, 1, 8, new byte[8])));
        });
        mode.SelectOcr(); Assert.Equal(0, count);
        await Assert.ThrowsAsync<InvalidOperationException>(() => mode.ScreenshotAsync(default));
        await mode.OcrAsync(default); await mode.OcrAsync(default);
        Assert.Equal(2, count); Assert.Null(mode.Frozen);
        mode.BackToChoosing(); mode.SelectVideo();
        await Assert.ThrowsAsync<InvalidOperationException>(() => mode.OcrAsync(default));
    }

    private sealed class Download(byte[] bytes) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
    }
}

[Collection("Avalonia UI")]
public sealed class OcrUiTests(UiTestFixture ui)
{
    [Theory]
    [InlineData(ShareVibeX.Core.Localization.AppLanguage.English)]
    [InlineData(ShareVibeX.Core.Localization.AppLanguage.Russian)]
    public Task LanguageSettingsFitInsideTheWindow(ShareVibeX.Core.Localization.AppLanguage language)=>ui.Run(()=>
    {
        var previous=ShareVibeX.Core.Localization.Loc.Language;
        ShareVibeX.Core.Localization.Loc.Language=language;
        var theme=new Avalonia.Themes.Fluent.FluentTheme();Application.Current!.Styles.Add(theme);
        var window=new SettingsWindow(new(),_=>Task.CompletedTask,_=>{});
        try
        {
            window.Show();window.UpdateLayout();
            var navigation=window.GetVisualDescendants().OfType<TabControl>().Single(c=>AutomationProperties.GetName(c)=="Settings sections");
            navigation.SelectedIndex=3;window.UpdateLayout();
            var page=Assert.IsType<Border>(Assert.IsType<TabItem>(navigation.SelectedItem).Content);
            var content=Assert.IsType<OcrSettingsPage>(page.Child);
            var last=content.Children.Last();
            var bottom=last.TranslatePoint(new Point(last.Bounds.Width,last.Bounds.Height),page);
            Assert.NotNull(bottom);Assert.InRange(bottom.Value.Y,1,page.Bounds.Height+1);Assert.InRange(bottom.Value.X,1,page.Bounds.Width+1);
        }
        finally{window.Close();Application.Current!.Styles.Remove(theme);ShareVibeX.Core.Localization.Loc.Language=previous;}
    });
    [Fact]
    public Task EnterOnLanguageSelectorDoesNotStartRecognition()=>ui.Run(async()=>
    {
        var theme=new Avalonia.Themes.Fluent.FluentTheme();Application.Current!.Styles.Add(theme);
        try
        {
            using var test=new OverlayHarness();
            var running=test.Start();test.SelectRegion();test.Click("OCR");test.Window.UpdateLayout();
            var selector=test.Window.GetLogicalDescendants().OfType<ComboBox>().Single(c=>AutomationProperties.GetName(c)=="OCR language");
            selector.Focus();selector.IsDropDownOpen=true;test.Window.UpdateLayout();
            selector.SelectedItem=OcrLanguages.Get(OcrLanguages.Russian);
            test.Window.KeyPress(Key.Enter,RawInputModifiers.None,PhysicalKey.Enter,null);
            Assert.False(running.IsCompleted);Assert.Equal(0,test.Source.Captures);Assert.Null(test.Recognized);
            selector.IsDropDownOpen=false;
            test.Click("Copy OCR text");await running.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal(OcrLanguages.Russian,test.RecognizedOptions!.Language);
        }
        finally{Application.Current!.Styles.Remove(theme);}
    });
    [Theory]
    [InlineData(true)] [InlineData(false)]
    public Task LanguageChoiceIsForwardedToRecognition(bool fromSavedSettings)=>ui.Run(async()=>
    {
        using var test=new OverlayHarness(language:fromSavedSettings?OcrLanguages.Russian:OcrLanguages.Multilingual);
        var running=test.Start();test.SelectRegion();test.Click("OCR");
        var language=test.Window.GetLogicalDescendants().OfType<ComboBox>().Single(c=>AutomationProperties.GetName(c)=="OCR language");
        Assert.Equal(fromSavedSettings?OcrLanguages.Russian:OcrLanguages.Multilingual,Assert.IsType<OcrLanguageChoice>(language.SelectedItem).Id);
        language.SelectedItem=OcrLanguages.Get(OcrLanguages.Russian);
        test.Click("Back from OCR");test.Click("OCR");
        test.Click("Copy OCR text");
        await running.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(OcrLanguages.Russian,test.RecognizedOptions!.Language);
    });
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public Task OcrCopiesFreshSelectedTextUsingButtonOrKeyboard(bool keyboard) => ui.Run(async () =>
    {
        using var test = new OverlayHarness();
        var running = test.Start(); test.SelectRegion(); test.Click("OCR");
        Assert.Equal(0, test.Source.Captures);
        test.Source.Value = 85;
        if (keyboard) test.Window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.C, KeyModifiers = KeyModifiers.Control });
        else test.Click("Copy OCR text");
        Assert.Null(await running.WaitAsync(TimeSpan.FromSeconds(3)));
        Assert.Equal("sample text", test.Copied);
        Assert.Equal(140, test.Recognized!.Width); Assert.Equal(80, test.Recognized.Height);
        Assert.Equal(85, test.Recognized.Bgra32[0]);
        Assert.True(test.Source.Hidden); Assert.Equal(1, test.Source.Captures);
        Assert.False(test.Window.IsVisible);
    });

    [Fact]
    public Task DirectOcrStartsWithRegionSelectionAndRecognizesOnlyAfterConfirmation() => ui.Run(async () =>
    {
        using var test = new OverlayHarness(CaptureInteractionMode.Ocr);
        var running = test.Start();
        Assert.Equal(0, test.Source.Captures); Assert.Null(test.Recognized); Assert.Null(test.Copied);
        test.SelectRegion();
        Assert.Equal(0, test.Source.Captures); Assert.Null(test.Copied);
        test.Source.Value = 73;
        test.Window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        Assert.Null(await running.WaitAsync(TimeSpan.FromSeconds(3)));
        Assert.Equal("sample text", test.Copied); Assert.Equal(1, test.Source.Captures);
        Assert.Equal(73, test.Recognized!.Bgra32[0]); Assert.Equal(140, test.Recognized.Width);
        Assert.True(test.Source.Hidden);
    });

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public Task FailedOrEmptyRecognitionPreservesClipboardAndAllowsRetry(bool failure) => ui.Run(async () =>
    {
        using var test = new OverlayHarness();
        var running = test.Start(); test.SelectRegion(); test.Click("OCR");
        test.Result = failure ? null : "";
        test.Click("Copy OCR text");
        Assert.False(running.IsCompleted); Assert.Null(test.Copied);
        var toolbar = test.Window.GetVisualDescendants().OfType<CaptureModeToolbar>().Single();
        Assert.False(string.IsNullOrWhiteSpace(toolbar.Status.Text));
        test.Result = "retry succeeded"; test.Click("Copy OCR text");
        await running.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal("retry succeeded", test.Copied);
    });

    [Fact]
    public Task OcrSettingsAutosaveAndShowInstallForMissingModels() => ui.Run(async () =>
    {
        var theme = new Avalonia.Themes.Fluent.FluentTheme();
        Application.Current!.Styles.Add(theme);
        var saved = new TaskCompletionSource<AppSettings>(TaskCreationOptions.RunContinuationsAsynchronously);
        var settings = new AppSettings { Ocr = new() { ModelDirectory = "missing-ocr-" + Guid.NewGuid().ToString("N") } };
        var window = new SettingsWindow(settings, value => { saved.TrySetResult(value); return Task.CompletedTask; }, _ => { });
        try
        {
            window.Show(); window.UpdateLayout();
            var navigation = window.GetVisualDescendants().OfType<TabControl>().Single(c => AutomationProperties.GetName(c) == "Settings sections");
            navigation.SelectedIndex = 3; window.UpdateLayout();
            var button = window.GetVisualDescendants().OfType<Button>().Single(c => AutomationProperties.GetName(c) == "Install or test OCR");
            Assert.Equal("Install", button.Content);
            window.GetVisualDescendants().OfType<ComboBox>().Single(c=>AutomationProperties.GetName(c)=="Default OCR language").SelectedItem=OcrLanguages.Get(OcrLanguages.Russian);
            window.GetVisualDescendants().OfType<NumericUpDown>().Single(c => AutomationProperties.GetName(c) == "OCR minimum confidence").Value = 0.75m;
            var result = await saved.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal(0.75, result.OcrDefaults.MinimumConfidence);
            Assert.Equal(OcrLanguages.Russian,result.OcrDefaults.Language);
            Assert.Equal(settings.OcrDefaults.ModelDirectory, result.OcrDefaults.ModelDirectory);
            Assert.True(result.OcrDefaults.PreserveLineBreaks);
        }
        finally { window.Close(); Application.Current!.Styles.Remove(theme); }
    });

    private sealed class OverlayHarness : IDisposable
    {
        public Window Window { get; } = new();
        public Source Source { get; }
        public string? Result = "sample text", Copied;
        public CapturedFrame? Recognized;
        public OcrOptions? RecognizedOptions;
        private readonly ClipboardImageOwner clipboard = new();
        private readonly SelectionOverlayController controller;
        public OverlayHarness(CaptureInteractionMode initialMode=CaptureInteractionMode.Choosing,string language=OcrLanguages.Multilingual)
        {
            Source = new(Window);
            controller = new(Source, clipboard, new AppSettings(){Ocr=new(){Language=language}}, windowFactory: () => Window,
                waitForDesktop: _ => { Assert.False(Window.IsVisible); return Task.CompletedTask; })
            {
                InitialMode = initialMode,
                RecognizeText = (frame, options, _) =>
                {
                    Recognized = frame;
                    RecognizedOptions=options;
                    return Result is null ? Task.FromException<string>(new IOException("recognition failed")) : Task.FromResult(Result);
                },
                PublishText = (_, text) => { Copied = text; return Task.CompletedTask; }
            };
        }
        public Task<CaptureSession?> Start() => controller.SelectAsync(DesktopLayout.FromMonitors(Source.GetMonitors()), default);
        public void SelectRegion()
        {
            Window.MouseDown(new Point(100, 150), MouseButton.Left); Window.MouseMove(new Point(240, 230)); Window.MouseUp(new Point(240, 230), MouseButton.Left);
        }
        public void Click(string name) => Window.GetLogicalDescendants().OfType<Button>().Single(c => AutomationProperties.GetName(c) == name)
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        public void Dispose() { Window.Close(); clipboard.Dispose(); }
    }

    private sealed class Source(Window window) : IDesktopCapture
    {
        public int Captures; public byte Value; public bool Hidden;
        public IReadOnlyList<MonitorInfo> GetMonitors() => [new("test", new(0, 0, 800, 600), 1)];
        public Task<DesktopSnapshot> CaptureAsync(CancellationToken token = default)
        {
            Captures++; Hidden = !window.IsVisible;
            var pixels = new byte[800 * 600 * 4];
            for (var i = 0; i < pixels.Length; i += 4) { pixels[i] = Value; pixels[i + 3] = 255; }
            return Task.FromResult(new DesktopSnapshot(new(0, 0, 800, 600), GetMonitors(), new(800, 600, 3200, pixels)));
        }
    }
}
