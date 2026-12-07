using ShareVibeX.Core.Platform;

namespace ShareVibeX.App.Startup;

// Stage new registrations before replacing the active set, including when keys are swapped.
public sealed class CaptureHotkeys(Func<IGlobalHotkey> create) : IDisposable
{
    private Dictionary<HotkeyGesture, Registration> active = [];

    public void Apply(params (string Gesture, Action Trigger)[] shortcuts)
    {
        var requested = shortcuts.Where(item => !string.IsNullOrWhiteSpace(item.Gesture)).Select(item => (Gesture: HotkeyGesture.Parse(item.Gesture), item.Trigger)).ToArray();
        if (requested.Select(item => item.Gesture).Distinct().Count() != requested.Length)
            throw new ArgumentException(Loc.T("Capture shortcuts must use different key combinations."));

        var added = new Dictionary<HotkeyGesture, Registration>();
        try
        {
            foreach (var item in requested)
            {
                if (active.ContainsKey(item.Gesture)) continue;
                var registration = new Registration(create(), item.Trigger);
                added.Add(item.Gesture, registration);
                registration.Hotkey.Register(item.Gesture.ToString(), () => registration.Trigger());
            }
        }
        catch
        {
            foreach (var registration in added.Values) registration.Hotkey.Dispose();
            throw;
        }

        var next = new Dictionary<HotkeyGesture, Registration>();
        foreach (var item in requested)
        {
            var registration = active.TryGetValue(item.Gesture, out var existing) ? existing : added[item.Gesture];
            registration.Trigger = item.Trigger;
            next.Add(item.Gesture, registration);
        }
        foreach (var item in active)
            if (!next.ContainsKey(item.Key)) item.Value.Hotkey.Dispose();
        active = next;
    }

    public void Dispose()
    {
        foreach (var registration in active.Values) registration.Hotkey.Dispose();
        active.Clear();
    }

    private sealed class Registration(IGlobalHotkey hotkey, Action trigger)
    {
        public IGlobalHotkey Hotkey { get; } = hotkey;
        public Action Trigger { get; set; } = trigger;
    }
}
