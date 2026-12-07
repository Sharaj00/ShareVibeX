using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;


using ShareVibeX.Core.Platform;

namespace ShareVibeX.App.Views;

internal sealed class HotkeyEditor : Grid
{
    private readonly Button change;
    private readonly Button? clear;
    private readonly bool allowEmpty;

    private bool listening;
    public event Action? ShortcutChanged;
    public string Shortcut { get; private set; }

    public HotkeyEditor(string shortcut, string name = "Change shortcut", bool allowEmpty = false)
    {
        this.allowEmpty = allowEmpty;
        ColumnDefinitions = new("*,Auto"); ColumnSpacing = 4;
        Shortcut = shortcut ?? "";
        change = Ui.Button(Shortcut.Length == 0 ? "Not assigned" : Shortcut, ToggleListening);
        change.Padding = new Avalonia.Thickness(10,6);
        change.MinHeight = 36; change.FontSize = 13;
        change.HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
        change.VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center;
        change.ContentTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<string>((text,_) =>
            new TextBlock { Text = text, TextWrapping = Avalonia.Media.TextWrapping.Wrap, TextAlignment = Avalonia.Media.TextAlignment.Center });
        AutomationProperties.SetName(change, Loc.T(name));
        ToolTip.SetTip(change, Loc.T(name));

        Children.Add(change);
        if (allowEmpty)
        {
            clear = Ui.Button("×", ClearShortcut);
            clear.Padding = new Avalonia.Thickness(6, 4);
            clear.Width = 30; clear.MinHeight = 36; clear.FontSize = 14;
            clear.IsEnabled = Shortcut.Length > 0;
            AutomationProperties.SetName(clear, Loc.T("Clear shortcut"));
            AutomationProperties.SetAutomationId(clear, name + ".Clear");
            ToolTip.SetTip(clear, Loc.T("Clear shortcut"));
            SetColumn(clear, 1); Children.Add(clear);
        }
        change.LostFocus += (_, _) => Cancel();
        change.AddHandler(KeyDownEvent, CaptureKey, RoutingStrategies.Tunnel);
        change.AddHandler(KeyUpEvent, (_, e) =>
        {
            if (e.PhysicalKey == PhysicalKey.PrintScreen) CaptureKey(change, e);
        }, RoutingStrategies.Tunnel);
    }

    private void ToggleListening()
    {
        if (listening) { Cancel(); return; }
        change.Focus();
        listening = true;
        change.Content = Loc.T("Press a key or combination…");
    }

    public void Cancel()
    {
        listening = false;
        change.Content = Shortcut.Length == 0 ? Loc.T("Not assigned") : Shortcut;
        if (clear is not null) clear.IsEnabled = Shortcut.Length > 0;
    }

    private void ClearShortcut()
    {
        if (!allowEmpty) return;
        var previous = Shortcut;
        Shortcut = ""; Cancel();
        if (previous.Length > 0) ShortcutChanged?.Invoke();
    }

    public bool TryCaptureRegisteredShortcut(string shortcut)
    {
        if (!listening) return false;
        var previous=Shortcut;
        Shortcut = HotkeyGesture.Parse(shortcut).ToString();
        Cancel();
        if(Shortcut!=previous)ShortcutChanged?.Invoke();
        return true;
    }

    private void CaptureKey(object? sender, KeyEventArgs e)
    {
        if (!listening || e.Key == Key.Tab) return;
        e.Handled = true;
        if (e.Key == Key.Escape) { Cancel(); return; }
        if (allowEmpty && (e.Key is Key.Back or Key.Delete)) { ClearShortcut(); return; }
        uint modifiers = 0;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Alt)) modifiers |= 1;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control)) modifiers |= 2;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) modifiers |= 4;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Meta)) modifiers |= 8;

        var key = e.PhysicalKey;
        var code = key switch
        {
            PhysicalKey.PrintScreen => 44,
            >= PhysicalKey.F1 and <= PhysicalKey.F12 => 112 + (key - PhysicalKey.F1),
            >= PhysicalKey.A and <= PhysicalKey.Z => 'A' + (key - PhysicalKey.A),
            >= PhysicalKey.Digit0 and <= PhysicalKey.Digit9 => '0' + (key - PhysicalKey.Digit0),
            _ => 0
        };
        if (code == 0 || (modifiers == 0 && code is (>= '0' and <= '9') or (>= 'A' and <= 'Z'))) return;
        TryCaptureRegisteredShortcut(new HotkeyGesture(modifiers, (uint)code).ToString());
    }
}
