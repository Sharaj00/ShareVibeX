using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Avalonia.Styling;
using ShareVibeX.App.Views;
using ShareVibeX.Core.Localization;
using ShareVibeX.Core.Settings;

namespace ShareVibeX.App.Tests;

[Collection("Avalonia UI")]
public sealed class CaptureShortcutSettingsTests(UiTestFixture ui)
{
    [Theory]
    [InlineData(AppLanguage.English)] [InlineData(AppLanguage.Russian)]
    public Task PopupFitsAllRowsAndButtonTextWithApplicationPadding(AppLanguage language)=>ui.Run(()=>
    {
        var previous=Loc.Language;Loc.Language=language;
        var theme=new Avalonia.Themes.Fluent.FluentTheme();Avalonia.Application.Current!.Styles.Add(theme);
        var window=new SettingsWindow(AppSettings.FactoryDefaults,_=>Task.CompletedTask,_=>{}){FontSize=14,RequestedThemeVariant=Avalonia.Styling.ThemeVariant.Dark};
        window.Styles.Add(new Avalonia.Styling.Style(selector=>selector.OfType<Button>())
        {Setters={new Avalonia.Styling.Setter(Avalonia.Controls.Primitives.TemplatedControl.PaddingProperty,new Avalonia.Thickness(16,10))}});
        try
        {
            window.Show();window.UpdateLayout();var (_,menu)=OpenHotkeys(window);
            var popup=TopLevel.GetTopLevel(menu)!;popup.UpdateLayout();
            Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            var presenter=menu.GetVisualAncestors().OfType<Control>().First(control=>control.GetType().Name=="FlyoutPresenter");
            var directory=System.IO.Path.GetFullPath(".tools/visual-checks");System.IO.Directory.CreateDirectory(directory);
            using(var bitmap=new Avalonia.Media.Imaging.RenderTargetBitmap(new Avalonia.PixelSize((int)Math.Ceiling(presenter.Bounds.Width),(int)Math.Ceiling(presenter.Bounds.Height)),new Avalonia.Vector(96,96)))
            {bitmap.Render(presenter);bitmap.Save(System.IO.Path.Combine(directory,$"hotkeys-{language}.png"),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);}
            CheckFits();
            var opener=window.GetVisualDescendants().OfType<Button>().Single(item=>AutomationProperties.GetName(item)=="Hotkeys");
            Assert.All(opener.GetVisualDescendants().OfType<TextBlock>(),text=>Assert.True(text.TextLayout.Height<=text.Bounds.Height+1));
            var change=menu.GetVisualDescendants().OfType<Button>().Single(item=>AutomationProperties.GetName(item)==Loc.T("Change screenshot shortcut"));
            change.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));window.UpdateLayout();CheckFits();
            Assert.True(window.TryCaptureRegisteredShortcut("Ctrl+Alt+Shift+Win+PrintScreen"));
            window.UpdateLayout();CheckFits();

            void CheckFits()
            {
                foreach(var scroller in menu.GetVisualAncestors().OfType<ScrollViewer>())
                    Assert.True(scroller.Extent.Width<=scroller.Viewport.Width+1,$"Horizontal overflow: {scroller.Extent} / {scroller.Viewport}");
                Assert.Equal(4,menu.Children.Count);
                foreach(var text in menu.GetVisualDescendants().OfType<TextBlock>().Where(text=>!string.IsNullOrEmpty(text.Text)))
                {
                    Assert.True(text.TextLayout.Height<=text.Bounds.Height+1,$"Clipped height: {text.Text}: {text.TextLayout.Height} / {text.Bounds.Height}");
                    Assert.True(text.TextLayout.Width<=text.Bounds.Width+1,$"Clipped width: {text.Text}: {text.TextLayout.Width} / {text.Bounds.Width}");
                }
            }
        }
        finally{window.Close();Avalonia.Application.Current!.Styles.Remove(theme);Loc.Language=previous;}
    });

    internal static (Flyout Flyout, StackPanel Menu) OpenHotkeys(Window window)
    {
        var opener=window.GetVisualDescendants().OfType<Button>().Single(item=>AutomationProperties.GetName(item)=="Hotkeys");
        var flyout=Assert.IsType<Flyout>(opener.Flyout);
        flyout.ShowAt(opener);
        var menu=Assert.IsType<StackPanel>(flyout.Content);menu.UpdateLayout();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.True(flyout.IsOpen);
        return (flyout,menu);
    }

    [Fact]
    public Task MenuHasFourAssignmentsAndStopsListeningWhenClosed()=>ui.Run(()=>
    {
        var theme=new Avalonia.Themes.Fluent.FluentTheme();Avalonia.Application.Current!.Styles.Add(theme);
        var window=new SettingsWindow(AppSettings.FactoryDefaults,_=>Task.CompletedTask,_=>{});
        try
        {
            window.Show();window.UpdateLayout();
            var (flyout,menu)=OpenHotkeys(window);
            Assert.Equal(4,menu.Children.Count);
            var editors=menu.GetLogicalDescendants().OfType<HotkeyEditor>().Distinct().ToArray();
            Assert.Equal(4,editors.Length);Assert.Equal("PrintScreen",editors[0].Shortcut);
            Assert.All(editors.Skip(1),editor=>Assert.Empty(editor.Shortcut));
            var change=menu.GetVisualDescendants().OfType<Button>().Single(item=>AutomationProperties.GetName(item)==Loc.T("Change screenshot shortcut"));
            Assert.Equal(Loc.T("Not assigned"),change.Content);
            change.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            flyout.Hide();Assert.False(window.TryCaptureRegisteredShortcut("F8"));
            Assert.Empty(editors[1].Shortcut);
        }
        finally{window.Close();Avalonia.Application.Current!.Styles.Remove(theme);}
    });

    [Theory]
    [InlineData("Change screenshot shortcut",false)]
    [InlineData("Change video shortcut",true)]
    [InlineData("Change OCR shortcut",false)]
    public Task OptionalAssignmentCanBeClearedAndSaved(string name,bool keyboard)=>ui.Run(async()=>
    {
        var theme=new Avalonia.Themes.Fluent.FluentTheme();Avalonia.Application.Current!.Styles.Add(theme);
        var saved=new TaskCompletionSource<AppSettings>(TaskCreationOptions.RunContinuationsAsynchronously);
        var previous=AppSettings.FactoryDefaults with{ScreenshotHotkey="F8",VideoHotkey="F9",OcrHotkey="F10"};
        var window=new SettingsWindow(previous,value=>{saved.TrySetResult(value);return Task.CompletedTask;},_=>{});
        try
        {
            window.Show();window.UpdateLayout();var (_,menu)=OpenHotkeys(window);
            var button=menu.GetVisualDescendants().OfType<Button>().Single(item=>AutomationProperties.GetName(item)==Loc.T(name));
            if(keyboard)
            {
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.KeyPress(Key.Delete,RawInputModifiers.None,PhysicalKey.Delete,null);
            }
            else menu.GetVisualDescendants().OfType<Button>().Single(item=>AutomationProperties.GetAutomationId(item)==name+".Clear")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var result=await saved.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal(Loc.T("Not assigned"),button.Content);
            Assert.Equal(previous.CaptureHotkey,result.CaptureHotkey);
            Assert.Equal(name=="Change screenshot shortcut"?"":previous.ScreenshotHotkey,result.ScreenshotHotkey);
            Assert.Equal(name=="Change video shortcut"?"":previous.VideoHotkey,result.VideoHotkey);
            Assert.Equal(name=="Change OCR shortcut"?"":previous.OcrHotkey,result.OcrHotkey);
        }
        finally{window.Close();Avalonia.Application.Current!.Styles.Remove(theme);}
    });

    [Theory]
    [InlineData("Screenshot")] [InlineData("Video")] [InlineData("OCR")]
    public Task RegisteredShortcutIsCapturedByTheSelectedDirectModeEditor(string mode) => ui.Run(async () =>
    {
        var saved = new TaskCompletionSource<AppSettings>(TaskCreationOptions.RunContinuationsAsynchronously);
        var theme = new Avalonia.Themes.Fluent.FluentTheme();
        Avalonia.Application.Current!.Styles.Add(theme);
        var previous = new AppSettings();
        var window = new SettingsWindow(previous, settings => { saved.TrySetResult(settings); return Task.CompletedTask; }, _ => { });
        try
        {
            window.Show(); window.UpdateLayout();
            var (_, menu)=OpenHotkeys(window);
            var name = mode switch { "Video" => "Change video shortcut", "OCR" => "Change OCR shortcut", _ => "Change screenshot shortcut" };
            var button = menu.GetVisualDescendants().OfType<Button>().Single(item => AutomationProperties.GetName(item) == Loc.T(name));
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.True(window.TryCaptureRegisteredShortcut(previous.CaptureHotkey));
            Assert.False(window.TryCaptureRegisteredShortcut(previous.CaptureHotkey));
            var result = await saved.Task.WaitAsync(TimeSpan.FromSeconds(3));
            var expected = mode switch
            {
                "Video" => previous with { VideoHotkey = previous.CaptureHotkey },
                "OCR" => previous with { OcrHotkey = previous.CaptureHotkey },
                _ => previous with { ScreenshotHotkey = previous.CaptureHotkey }
            };
            Assert.Equal((expected.CaptureHotkey, expected.ScreenshotHotkey, expected.VideoHotkey, expected.OcrHotkey),
                (result.CaptureHotkey, result.ScreenshotHotkey, result.VideoHotkey, result.OcrHotkey));
        }
        finally { window.Close(); Avalonia.Application.Current!.Styles.Remove(theme); }
    });
}
