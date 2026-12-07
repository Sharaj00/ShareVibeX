using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Threading;
using ShareVibeX.App.Capture;
using ShareVibeX.App.Playback;
using ShareVibeX.App.Recording;
using ShareVibeX.App.Views;
using ShareVibeX.Core.Recording;

namespace ShareVibeX.App.Linux;

internal static class LinuxDesktop
{
    public static bool IsWayland => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")) ||
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WAYLAND_SOCKET")) ||
        string.Equals(Environment.GetEnvironmentVariable("XDG_SESSION_TYPE"), "wayland", StringComparison.OrdinalIgnoreCase);

    public static void Attach(App app, IClassicDesktopStyleApplicationLifetime desktop)
    {
        var wayland = IsWayland;
        LinuxFrameSource? source = null;
        var audio = new LinuxRecordingAudio();
        var microphones = new MicrophoneAvailability(audio);
        var clipboard = new ClipboardImageOwner();
        var recording = new RecordingService(new RecordingEngine(new ProcessCommandRunner(), new FfmpegRecordingProcessFactory(), audio,
            openPlatformVideo: (region, options, token) => new LinuxVideoInput(
                source ?? throw new IOException(Loc.T("Open a Linux capture source first.")), region, options.FrameRate, token)));
        var preview = new RecordingPreviewHost(new FfmpegPreviewDecoderFactory(), new LinuxPreviewAudio(), app.History,
            notice => Notify(app, notice.Title));
        CancellationTokenSource? captureCancellation = null;
        Task? captureTask = null;
        var launcher = new Window { Title = "ShareVibeX", Width = 430, SizeToContent = SizeToContent.Height, CanResize = false };
        desktop.MainWindow = launcher;
        Ui.WindowStyle(launcher);
        var hint = Ui.Text("", 13, muted: true);
        var status = Ui.Text("Ready to capture", 13);
        var capture = Ui.Button("Capture region", app.RequestCapture, true);
        var settings = Ui.Button("Settings", app.OpenSettings);
        var pause = Ui.Button("Pause", () => RunControl(recording.TogglePauseAsync));
        var stop = Ui.Button("Stop recording", () => RunControl(recording.StopAsync));
        var cancel = Ui.Button("Cancel recording", () => RunControl(recording.CancelAsync));
        var exit = Ui.Button("Exit", app.Exit);
        var controls = Ui.Stack(pause, stop, cancel);
        var content = Ui.Stack(Ui.Text("ShareVibeX", 22), hint, status, capture, controls, settings, exit);
        content.Margin = new Thickness(20);
        launcher.Content = content;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        timer.Tick += (_, _) => { if (recording.IsActive) status.Text = recording.Status; };
        app.StatusChanged += message => status.Text = message;
        app.SettingsChanged += _ => Refresh();
        app.CaptureRequested += () =>
        {
            if (captureTask is { IsCompleted: false } || app.IsExiting) return;
            if (recording.HasPendingResult) { preview.Activate(); return; }
            captureTask = CaptureAsync();
        };
        launcher.KeyDown += (_, args) =>
        {
            if (!args.KeyModifiers.HasFlag(KeyModifiers.Control)) return;
            switch (args.Key)
            {
                case Key.Q: app.Exit(); break;
                case Key.R when recording.IsActive: RunControl(recording.StopAsync); break;
                case Key.R: app.RequestCapture(); break;
                case Key.P when recording.Session.CanPause: RunControl(recording.TogglePauseAsync); break;
                default: return;
            }
            args.Handled = true;
        };
        launcher.Closing += (_, args) => { if (!app.IsExiting) { args.Cancel = true; app.Exit(); } };
        recording.Changed += () =>
        {
            if (Dispatcher.UIThread.CheckAccess()) Refresh();
            else Dispatcher.UIThread.Post(Refresh);
        };
        preview.Closed += () => { if (recording.HasPendingResult) recording.Session.ReleaseResult(); };
        app.StopRecording = recording.StopAsync;
        app.PrepareExit = async () =>
        {
            if (recording.IsActive) await recording.StopAsync();
            else captureCancellation?.Cancel();
            if (captureTask is not null) await captureTask;
            return await preview.RequestCloseAsync();
        };
        desktop.Exit += (_, _) => { timer.Stop(); clipboard.Dispose(); };
        timer.Start();
        Refresh();

        void Refresh()
        {
            var active = recording.IsActive;
            app.SetRecordingActive(active);
            app.SetRecordingResultPending(recording.HasPendingResult);
            hint.Text = Loc.T(active
                ? "Recording controls can appear in a captured monitor. Keep this window outside the region or minimize it."
                : wayland ? "Wayland · Select a monitor or window in the desktop sharing dialog."
                    : "X11 · Capture a region from the desktop.");
            capture.Content = Loc.T("Capture region");
            settings.Content = Loc.T("Settings");
            exit.Content = Loc.T("Exit");
            capture.IsVisible = !active;
            capture.IsEnabled = !recording.HasPendingResult;
            controls.IsVisible = active;
            settings.IsVisible = !active;
            pause.IsEnabled = recording.Session.CanPause;
            pause.Content = Loc.T(recording.Session.State == RecordingSessionState.Paused ? "Resume" : "Pause");
            stop.Content = Loc.T("Stop recording");
            cancel.Content = Loc.T("Cancel recording");
        }

        async void RunControl(Func<Task> action)
        {
            try { await action(); }
            catch (Exception error) { DiagnosticLog.Error("Linux recording control failed: " + error); app.ReportStatus(error.Message); }
        }

        async Task CaptureAsync()
        {
            using var cancellation = new CancellationTokenSource();
            captureCancellation = cancellation;
            var token = cancellation.Token;
            var current = app.Settings;
            var screen = launcher.Screens.ScreenFromWindow(launcher) ?? launcher.Screens.Primary;
            var availableWidth = (screen?.WorkingArea.Width ?? 1280) / (screen?.Scaling ?? 1) - 64;
            var availableHeight = (screen?.WorkingArea.Height ?? 720) / (screen?.Scaling ?? 1) - 100;
            var restore = app.HideSettingsForCapture();
            launcher.Hide();
            var recordingStarted = false;
            try
            {
                await Task.Delay(160, token);
                source = await LinuxFrameSource.OpenAsync(wayland, current.RecordingDefaults.FrameRate,
                    current.RecordingDefaults.IncludeCursor, token);
                if (source is null) { app.ReportStatus("Capture canceled."); return; }
                var frozen = source.Fit(availableWidth, availableHeight);
                app.History.Current = new("Desktop", DateTime.Now);
                var editor = new SelectionOverlayController(source, clipboard, current,
                    record: async (request, ct) =>
                    {
                        var options = request.Options;
                        if (options.AudioSource == AudioSource.DirectShow || options.UseCustomCommand)
                            throw new NotSupportedException(Loc.T("Choose the built-in FFmpeg command and a Linux audio source."));
                        var start = recording.StartAsync(request, ct);
                        launcher.Show();
                        try { await start; }
                        catch { launcher.Hide(); throw; }
                        recordingStarted = true;
                    },
                    history: app.History, historyContext: app.History.Current,
                    completed: (saved, _) => Notify(app, saved ? "Screenshot saved" : "Screenshot copied"))
                { FrozenPreview = frozen, MicrophoneProbe = microphones.CheckAsync };
                await editor.SelectAsync(ShareVibeX.Core.Capture.DesktopLayout.FromMonitors(frozen.Monitors), token);
                if (!recordingStarted) return;
                var result = await recording.Session.Completion!;
                var canceled = recording.Session.State == RecordingSessionState.Idle && !result.Success;
                app.ReportStatus(canceled ? "Recording canceled." : RecordingService.Describe(result));
                if (!result.Success && !canceled && !app.IsExiting)
                    new RecordingErrorWindow(RecordingService.Describe(result)).Show();
                if (!recording.HasPendingResult || app.IsExiting) return;
                var captured = source;
                source = null;
                await captured.DisposeAsync();
                await preview.ShowEditableAsync(recording.Session.CreatePreviewMedia(), recording.Session.Region, frozen.Monitors,
                    recording.Session.Workspace!, recording.Session.Options, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested || recording.Session.State == RecordingSessionState.Idle)
            { app.ReportStatus("Capture canceled."); }
            catch (Exception error)
            {
                DiagnosticLog.Error("Linux capture failed: " + error);
                app.ReportStatus(error.Message);
            }
            finally
            {
                var captured = source;
                source = null;
                if (captured is not null)
                {
                    try { await captured.DisposeAsync(); }
                    catch (Exception error) { DiagnosticLog.Write("Linux capture cleanup: " + error.Message); }
                }
                captureCancellation = null;
                if (!app.IsExiting) { launcher.Show(); restore(); }
                Refresh();
            }
        }
    }

    private static async void Notify(App app, string title)
    {
        app.ReportStatus(title);
        if (!app.Settings.CompletionDefaults.ShowNotifications) return;
        try { await new ProcessCommandRunner().RunAsync("notify-send", ["--app-name=ShareVibeX", "ShareVibeX", Loc.T(title)], default); }
        catch (Exception error) { DiagnosticLog.Write("Desktop notification unavailable: " + error.Message); }
    }

    public static async Task<bool> TrashAsync(string path)
    {
        var result = await new ProcessCommandRunner().RunAsync("gio", ["trash", "--", path], default);
        if (result.ExitCode != 0) throw new IOException(result.StandardError.Trim());
        return true;
    }
}
