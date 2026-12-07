using ShareVibeX.App.Startup;
using ShareVibeX.Core.Platform;

namespace ShareVibeX.App.Tests;

public sealed class CaptureHotkeysTests
{
    [Fact]
    public void PartialFailurePreservesAllPreviousKeysAndCallbacks()
    {
        var registered = new Dictionary<string, FakeHotkey>();
        using var hotkeys = new CaptureHotkeys(() => new FakeHotkey(registered));
        var calls = new List<string>();
        hotkeys.Apply(("F1", () => calls.Add("old1")), ("F2", () => calls.Add("old2")));
        Assert.Throws<IOException>(() => hotkeys.Apply(("F1", () => calls.Add("new1")),
            ("F3", () => calls.Add("new3")), ("F12", () => { })));
        Assert.Equal(new[] { "F1", "F2" }, registered.Keys.Order().ToArray());
        registered["F1"].Trigger!(); registered["F2"].Trigger!();
        Assert.Equal(new[] { "old1", "old2" }, calls);
    }

    [Fact]
    public void SwappingKeysReusesRegistrationsAndUpdatesTheirActions()
    {
        var registered = new Dictionary<string, FakeHotkey>();
        var hotkeys = new CaptureHotkeys(() => new FakeHotkey(registered));
        var calls = new List<int>();
        hotkeys.Apply(("F1", () => calls.Add(1)), ("F2", () => calls.Add(2)));
        var first = registered["F1"];
        hotkeys.Apply(("F2", () => calls.Add(1)), ("F1", () => calls.Add(2)));
        Assert.Same(first, registered["F1"]);
        registered["F1"].Trigger!(); registered["F2"].Trigger!();
        Assert.Equal(new[] { 2, 1 }, calls);
        hotkeys.Dispose(); Assert.Empty(registered);
    }

    [Fact]
    public void EmptyAssignmentsAreNotRegisteredAndClearingRemovesThePreviousRegistration()
    {
        var registered=new Dictionary<string,FakeHotkey>();
        using var hotkeys=new CaptureHotkeys(()=>new FakeHotkey(registered));
        hotkeys.Apply(("PrintScreen",()=>{}),("",()=>{}),("",()=>{}),("",()=>{}));
        Assert.Equal("PrintScreen",Assert.Single(registered).Key);
        hotkeys.Apply(("PrintScreen",()=>{}),("F8",()=>{}),("",()=>{}),("",()=>{}));
        Assert.Equal(2,registered.Count);
        hotkeys.Apply(("PrintScreen",()=>{}),("",()=>{}),("",()=>{}),("",()=>{}));
        Assert.Equal("PrintScreen",Assert.Single(registered).Key);
    }

    [Fact]
    public void EquivalentDuplicatesAreRejectedBeforeChangingRegistrations()
    {
        var created = 0;
        using var hotkeys = new CaptureHotkeys(() => { created++; throw new Exception("Must not register"); });
        Assert.Throws<ArgumentException>(() => hotkeys.Apply(("Ctrl+Shift+F1", () => { }), ("shift+ctrl+f1", () => { })));
        Assert.Equal(0, created);
    }

    private sealed class FakeHotkey(Dictionary<string, FakeHotkey> registered) : IGlobalHotkey
    {
        private string? gesture;
        public Action? Trigger;
        public void Register(string value, Action trigger)
        {
            if (value == "F12") throw new IOException("Occupied shortcut");
            registered.Add(value, this); gesture = value; Trigger = trigger;
        }
        public void Unregister() { if (gesture is not null) registered.Remove(gesture); gesture = null; }
        public void Dispose() => Unregister();
    }
}
