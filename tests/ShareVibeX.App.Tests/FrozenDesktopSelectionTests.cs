using Avalonia.Controls;
using Avalonia.VisualTree;
using ShareVibeX.App.Capture;
using ShareVibeX.App.Editing;
using ShareVibeX.Core.Capture;
using ShareVibeX.Core.Platform;
using ShareVibeX.Core.Settings;

namespace ShareVibeX.App.Tests;

[Collection("Avalonia UI")]
public sealed class FrozenDesktopSelectionTests(UiTestFixture ui)
{
    [Fact]
    public Task DirectScreenshotSharesOneDesktopFrameAcrossAllMonitorOverlays() => ui.Run(async () =>
    {
        var windows = new List<Window>();
        var source = new Source(windows);
        using var clipboard = new ClipboardImageOwner();
        using var cancellation = new CancellationTokenSource();
        var controller = new SelectionOverlayController(source, clipboard, new AppSettings(),
            waitForDesktop: _ => Task.CompletedTask,
            windowFactory: () => { var window = new Window(); windows.Add(window); return window; })
            { InitialMode = CaptureInteractionMode.EditingScreenshot };
        var running = controller.SelectAsync(DesktopLayout.FromMonitors(source.GetMonitors()), cancellation.Token);
        try
        {
            Assert.Equal(1, source.Captures); Assert.Equal(2, windows.Count);
            var surfaces = windows.Select(window => window.GetVisualDescendants().OfType<EditorSurface>().Single()).ToArray();
            Assert.All(surfaces, surface => { Assert.False(surface.IsLiveSelection); Assert.False(surface.UseLocalCoordinates); });
            Assert.NotNull(surfaces[0].Image); Assert.Same(surfaces[0].Image, surfaces[1].Image);
            Assert.Equal(800, surfaces[0].Image!.PixelSize.Width);
            Assert.Equal(-400, windows[0].Position.X); Assert.Equal(0, windows[1].Position.X);
        }
        finally { cancellation.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running); }
        Assert.All(windows, window => Assert.False(window.IsVisible));
        Assert.Equal(1, source.Captures);
    });

    private sealed class Source(List<Window> windows) : IDesktopCapture
    {
        public int Captures;
        public IReadOnlyList<MonitorInfo> GetMonitors() => [new("left", new(-400, 0, 400, 300), 1), new("right", new(0, 0, 400, 300), 2)];
        public Task<DesktopSnapshot> CaptureAsync(CancellationToken token = default)
        {
            Assert.Empty(windows); Captures++;
            return Task.FromResult(new DesktopSnapshot(new(-400, 0, 800, 300), GetMonitors(), new(800, 300, 3200, new byte[3200 * 300])));
        }
    }
}
