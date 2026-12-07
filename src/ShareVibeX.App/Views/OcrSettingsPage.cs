using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using ShareVibeX.App.Ocr;
using ShareVibeX.Core.IO;
using ShareVibeX.Core.Settings;

namespace ShareVibeX.App.Views;

public sealed class OcrSettingsPage : StackPanel, IDisposable
{
    public event Action? SettingsChanged;
    private readonly TextBox directory;
    private readonly ComboBox language;
    private readonly NumericUpDown confidence;
    private readonly CheckBox lineBreaks, orientation;
    private readonly Button installTest;
    private readonly TextBlock status = Ui.Text("", 13, true);
    private readonly CancellationTokenSource lifetime = new();
    private bool busy;

    public OcrSettingsPage(OcrOptions options, Func<bool> canEdit)
    {
        Spacing = 10;
        directory = new TextBox { Text = options.ModelDirectory ?? "", PlaceholderText = OcrService.DefaultModelDirectory };
        AutomationProperties.SetName(directory, "OCR model folder");
        language = new ComboBox { ItemsSource = OcrLanguages.Supported, SelectedItem = OcrLanguages.Get(options.Language),
            MaxDropDownHeight = 280, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
        AutomationProperties.SetName(language, "Default OCR language");
        var browse = Ui.Button("…", async () =>
        {
            try
            {
                if (TopLevel.GetTopLevel(this) is not { } owner) return;
                var selected = await owner.StorageProvider.OpenFolderPickerAsync(new() { Title = Loc.T("OCR model folder"), AllowMultiple = false });
                if (!lifetime.IsCancellationRequested && selected.Count > 0) directory.Text = selected[0].TryGetLocalPath();
            }
            catch (Exception error) { if (!lifetime.IsCancellationRequested) status.Text = error.Message; }
        });
        AutomationProperties.SetName(browse, "Browse OCR model folder");
        installTest = Ui.Button("Install", async () =>
        {
            if (busy || !canEdit()) return;
            busy = true;
            directory.IsEnabled = browse.IsEnabled = language.IsEnabled = installTest!.IsEnabled = false;
            var selected = GetOptions();
            var installed = OcrService.IsInstalled(selected);
            status.Text = Loc.T(installed ? "Testing OCR…" : "Installing OCR models…");
            try
            {
                if (installed)
                {
                    await OcrService.Shared.TestAsync(selected, lifetime.Token);
                    if (!lifetime.IsCancellationRequested) status.Text = Loc.T("OCR is ready. Sample text recognized successfully.");
                }
                else
                {
                    await OcrService.Shared.InstallAsync(selected, lifetime.Token);
                    if (!lifetime.IsCancellationRequested)
                    {
                        directory.Text = Path.GetRelativePath(PortablePaths.BaseDirectory, OcrService.DefaultModelDirectory);
                        status.Text = Loc.T("OCR models installed. Press Test to check readiness.");
                    }
                }
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            catch (Exception error) { if (!lifetime.IsCancellationRequested) status.Text = Loc.T("OCR failed: ") + error.Message; }
            finally
            {
                busy = false;
                if (!lifetime.IsCancellationRequested)
                {
                    directory.IsEnabled = browse.IsEnabled = language.IsEnabled = installTest.IsEnabled = true;
                    UpdateButton();
                }
            }
        });
        AutomationProperties.SetName(installTest, "Install or test OCR");
        var paths = new Grid { ColumnDefinitions = new("*,Auto,Auto"), ColumnSpacing = 6, Children = { directory, browse, installTest } };
        Grid.SetColumn(browse, 1); Grid.SetColumn(installTest, 2);
        confidence = new NumericUpDown { Minimum = 0, Maximum = 1, Increment = 0.05m, FormatString = "0.00", Value = (decimal)options.MinimumConfidence };
        AutomationProperties.SetName(confidence, "OCR minimum confidence");
        lineBreaks = new CheckBox { IsChecked = options.PreserveLineBreaks };
        AutomationProperties.SetName(lineBreaks, "OCR preserve line breaks");
        orientation = new CheckBox { IsChecked = options.DetectOrientation };
        AutomationProperties.SetName(orientation, "OCR detect orientation");
        Children.Add(SettingsWindow.Heading("OCR · RapidOCR"));
        Children.Add(Ui.Text("Select a region, choose OCR and press Copy (Enter / Ctrl+C) to copy recognized text.", 13, true));
        Children.Add(Ui.Text("OCR model folder", 13));
        Children.Add(paths);
        Children.Add(Ui.Text("Install downloads verified models into the portable ocr folder. Relative paths use the application folder. Recognition works offline.", 12, true));
        Children.Add(status);
        Children.Add(SettingsWindow.Row("Recognition language", "Default language for new captures. It can be changed in the OCR toolbar.", language));
        Children.Add(SettingsWindow.Row("Minimum confidence", "Discard text lines below this confidence (0–1).", confidence));
        Children.Add(SettingsWindow.Row("Preserve line breaks", "Copy each detected text line on a separate line; disable to join lines with spaces.", lineBreaks));
        Children.Add(SettingsWindow.Row("Detect text orientation", "Correct upside-down text before recognition.", orientation));
        Children.Add(Ui.Text("Russian uses the PP-OCRv5 Cyrillic recognizer with the PP-OCRv6 small detector. Other listed languages share the multilingual PP-OCRv6 small recognizer. Select a language and press Install if its models are missing.", 12, true));
        var previous = GetOptions();
        void Changed()
        {
            var current = GetOptions();
            if (current == previous) return;
            previous = current;
            SettingsChanged?.Invoke();
        }
        directory.TextChanged += (_, _) => { UpdateButton(); Changed(); };
        language.SelectionChanged += (_, _) => { if(language.SelectedItem is null)return;status.Text="";UpdateButton();Changed(); };
        confidence.ValueChanged += (_, _) => { if (confidence.Value is not null) Changed(); };
        lineBreaks.IsCheckedChanged += (_, _) => Changed();
        orientation.IsCheckedChanged += (_, _) => Changed();
        UpdateButton();
    }

    private void UpdateButton() => installTest.Content = OcrService.IsInstalled(GetOptions()) ? "Test" : "Install";
    public OcrOptions GetOptions() => new()
    {
        ModelDirectory = string.IsNullOrWhiteSpace(directory.Text) ? null : directory.Text.Trim(),
        Language = ((OcrLanguageChoice)language.SelectedItem!).Id,
        MinimumConfidence = (double)(confidence.Value ?? 0.5m),
        PreserveLineBreaks = lineBreaks.IsChecked == true,
        DetectOrientation = orientation.IsChecked == true
    };
    public void Dispose() => lifetime.Cancel();
}
