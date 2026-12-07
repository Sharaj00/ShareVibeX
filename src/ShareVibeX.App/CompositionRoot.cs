using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using ShareVibeX.App.Capture;
using ShareVibeX.Core.Capture;
using ShareVibeX.Platform.Windows;
using ShareVibeX.App.Recording;
using ShareVibeX.Platform.Windows.Recording;
using ShareVibeX.App.Playback;
using ShareVibeX.Platform.Windows.Playback;


namespace ShareVibeX.App;

public static class CompositionRoot
{
    public static void Attach(App app, IClassicDesktopStyleApplicationLifetime lifetime)
    {
        if (!OperatingSystem.IsWindows())
        {
            app.ReportStatus(Loc.T("Screen capture is currently available on Windows. Linux support is planned."));
            return;
        }
        var feedback=new ShareVibeX.App.Notifications.CompletionNotificationService(()=>app.Settings.CompletionDefaults);
        var capture = new ScreenshotCaptureRouter(new ShareVibeX.Platform.Windows.Capture.WindowsGraphicsDesktopCapture(),
            new WindowsDesktopCapture(),()=>app.Settings.CaptureBackend,report=>
            {
                var method=report.EffectiveBackend==CaptureBackend.WindowsGraphicsCapture?"Windows Graphics Capture":"GDI";
                var message=report.FallbackReason is null?Loc.F("Screenshot source: {0}.",method):Loc.F("Screenshot source: GDI. WGC unavailable: {0}",report.FallbackReason);
                DiagnosticLog.Write(message);Dispatcher.UIThread.Post(()=>app.ReportStatus(message));
            });
        var clipboard = new ClipboardImageOwner();
        var recording=new RecordingService(new RecordingEngine(new ProcessCommandRunner(),new FfmpegRecordingProcessFactory(),new WindowsRecordingAudioFactory(),
            resolveWgc:new WindowsWgcVideoSourceResolver().Resolve,
            openMovableVideo:(region,monitor,options,token)=>new WindowsMovableRecordingVideo(region,monitor,options,token),
            openMovableWgc:WindowsMovableRecordingVideo.OpenWgc),preference:()=>app.Settings.CaptureBackend);
        var preview=new RecordingPreviewHost(new FfmpegPreviewDecoderFactory(),new WindowsPreviewAudioOutputFactory(),app.History,feedback.Publish);
        var microphones=new MicrophoneAvailability(new WindowsRecordingAudioFactory());
        var recordingControls=new RecordingControlPresenter(recording,capture.GetMonitors,preview:preview){MicrophoneProbe=microphones.CheckAsync};
        var presentation = new DesktopCapturePresentation(app,capture,clipboard,recording,recordingControls.StartAsync,feedback){MicrophoneProbe=microphones.CheckAsync};
        var elapsed=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(500)};
        var owned=false;
        elapsed.Tick+=(_,_)=>{if(recording.IsActive)app.ReportStatus(recording.Status+Loc.T(" · Stop: ")+app.Settings.CaptureHotkey+Loc.T(" / tray"));};
        recording.Changed+=()=>
        {
            void Apply()
            {
            if(recording.IsActive)feedback.Block();else if(recording.HasPendingResult)feedback.Unblock();
            app.SetRecordingActive(recording.IsActive);app.SetRecordingResultPending(recording.HasPendingResult);
            if(recording.IsActive){elapsed.Start();app.ReportStatus(recording.Status);}else elapsed.Stop();
            var currentOwnership=recording.IsActive||recording.HasPendingResult;
            if(owned&&!currentOwnership)presentation.RestoreAfterRecording();owned=currentOwnership;
            }
            if(Dispatcher.UIThread.CheckAccess())Apply();else Dispatcher.UIThread.Post(Apply);
        };
        recording.Finished+=outcome=>Dispatcher.UIThread.Post(()=>
        {
            try{if(!recording.HasPendingResult)presentation.RestoreAfterRecording();}catch(Exception error){DiagnosticLog.Write("Recording restore failed: "+error.Message);}
            if(outcome.Canceled)app.ReportStatus(Loc.T("Recording canceled."));
            else if(outcome.Result is {} result)
            {
                app.ReportStatus(RecordingService.Describe(result));
                if(!result.Success&&!outcome.StartupFailed&&!app.IsExiting)
                {
                    Task Discard()=>!recording.IsActive&&recording.Session.State==RecordingSessionState.Failed&&
                        ReferenceEquals(recording.Session.Workspace,outcome.Workspace)?recording.CancelAsync():Task.CompletedTask;
                    new RecordingErrorWindow(RecordingService.Describe(result),Discard).Show();
                }
            }
        });
        app.StopRecording=recording.StopAsync;
        app.PrepareExit=recordingControls.RequestExitAsync;
        var workflow = new CaptureWorkflow(new CaptureCoordinator(),capture,presentation);
        var hotkeys = new Startup.CaptureHotkeys(()=>new WindowsGlobalHotkey());
        var hotkeysInitialized=false;
        var running = false;
        void Start()=>StartMode(CaptureInteractionMode.Choosing);
        async void StartMode(CaptureInteractionMode mode)
        {
            if(recording.IsActive){DiagnosticLog.Write("Capture shortcut: stopping active recording");try{await recording.StopAsync();}catch(Exception error){DiagnosticLog.Error("Shortcut recording stop failed: "+error);app.ReportStatus(error.Message);}return;}
            if(recording.HasPendingResult){DiagnosticLog.Write("Capture shortcut: showing pending recording");recordingControls.Activate();return;}
            if(running||app.IsExiting)
            {
                DiagnosticLog.Write($"Capture request ignored: running={running}, exiting={app.IsExiting}");
                return;
            }
            running = true;presentation.InitialMode=mode;
            try { do { await workflow.StartAsync(); } while (presentation.RepeatRequested && !app.IsExiting); }
            catch(Exception error){DiagnosticLog.Write("Capture entry failed: "+error);app.ReportStatus(error.Message);}
            finally { running = false; }
        }
        app.CaptureRequested += Start;
        app.SettingsChanged += settings =>
        {
            Action Trigger(string gesture,CaptureInteractionMode mode)=>()=>
            {
                if(!app.TryCaptureRegisteredShortcut(gesture))
                    Dispatcher.UIThread.Post(()=>StartMode(mode),DispatcherPriority.Send);
            };
            var generic=(settings.CaptureHotkey,Trigger(settings.CaptureHotkey,CaptureInteractionMode.Choosing));
            // Keep the general capture shortcut available if an optional assignment is unavailable.
            if(!hotkeysInitialized){hotkeys.Apply(generic);hotkeysInitialized=true;}
            hotkeys.Apply(generic,
                (settings.ScreenshotHotkey,Trigger(settings.ScreenshotHotkey,CaptureInteractionMode.EditingScreenshot)),
                (settings.VideoHotkey,Trigger(settings.VideoHotkey,CaptureInteractionMode.Video)),
                (settings.OcrHotkey,Trigger(settings.OcrHotkey,CaptureInteractionMode.Ocr)));
        };
        lifetime.ShutdownRequested += (_, _) => workflow.Cancel();
        lifetime.Exit += (_, _) => { WindowsSelectionTools.ReleaseCursorConstraints();feedback.Dispose();elapsed.Stop();recordingControls.Dispose();workflow.Cancel(); hotkeys.Dispose(); clipboard.Dispose(); };
    }
}


