using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using ShareVibeX.App.Views;

namespace ShareVibeX.App.Recording;

internal sealed class RecordingErrorWindow : Window
{
    public RecordingErrorWindow(string message, Func<Task>? discard = null)
    {
        Title = Loc.T("Recording failed");
        Width = 680;
        Height = 460;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;
        Ui.WindowStyle(this);

        var error = ReadOnlyText(message);
        error.MaxHeight = 140;
        AutomationProperties.SetName(error, Loc.T("Recording error"));

        string log;
        try { log = DiagnosticLog.Read(); }
        catch (Exception readError) when (readError is IOException or UnauthorizedAccessException)
        {
            log = Loc.T("Could not read the diagnostic log.") + Environment.NewLine + readError.Message;
        }
        var logText = ReadOnlyText(log);
        logText.FontFamily = new FontFamily("monospace");
        logText.PlaceholderText = Loc.T("No diagnostic entries yet.");
        AutomationProperties.SetName(logText, Loc.T("Diagnostic log"));

        var label = Ui.Text("Diagnostic log");
        Grid.SetRow(label, 1);
        Grid.SetRow(logText, 2);
        var content = new Grid
        {
            Margin = new Thickness(16),
            RowDefinitions = new RowDefinitions(discard is null ? "Auto,Auto,*" : "Auto,Auto,*,Auto"),
            RowSpacing = 8,
            Children = { error, label, logText }
        };
        if (discard is not null)
        {
            var button = new Button { Content = Loc.T("Discard recording"), HorizontalAlignment = HorizontalAlignment.Right };
            button.Click += async (_, _) =>
            {
                button.IsEnabled = false;
                try { await discard(); Close(); }
                catch (Exception discardError)
                {
                    DiagnosticLog.Error("Recording discard failed: " + discardError);
                    error.Text = discardError.Message;
                    button.IsEnabled = true;
                }
            };
            Grid.SetRow(button, 3);
            content.Children.Add(button);
        }
        Content = content;
    }

    public async Task ShowUntilClosedAsync(PixelPoint anchor, CancellationToken token)
    {
        if (OperatingSystem.IsWindows() && Screens.ScreenFromPoint(anchor) is { } screen)
        {
            var area = screen.WorkingArea;
            Width = Math.Min(Width, area.Width / screen.Scaling);
            Height = Math.Min(Height, area.Height / screen.Scaling);
            WindowStartupLocation = WindowStartupLocation.Manual;
            Position = new(area.X + (area.Width - (int)(Width * screen.Scaling)) / 2,
                area.Y + (area.Height - (int)(Height * screen.Scaling)) / 2);
        }
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Closed += (_, _) => closed.TrySetResult();
        Show();
        try { await closed.Task.WaitAsync(token); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally { if (IsVisible) Close(); }
    }

    private static TextBox ReadOnlyText(string text)
    {
        var box = new TextBox { Text = text, IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap };
        ScrollViewer.SetVerticalScrollBarVisibility(box, ScrollBarVisibility.Auto);
        return box;
    }
}
