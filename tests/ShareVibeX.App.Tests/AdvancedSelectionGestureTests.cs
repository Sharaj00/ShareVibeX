using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using ShareVibeX.App.Editing;
using ShareVibeX.Core.Capture;
using ShareVibeX.Core.Settings;

namespace ShareVibeX.App.Tests;

[Collection("Avalonia UI")]
public sealed class AdvancedSelectionGestureTests(UiTestFixture ui)
{
    [Theory]
    [InlineData(true)] [InlineData(false)]
    public Task InitialClickDetectsCurrentWindowWithoutPriorMove(bool live)=>ui.Run(()=>
    {
        Run(new(){DetectWindows=true},(window,surface,state)=>
        {
            surface.DetectRegion=(_,_)=>new(100,100,250,150);
            window.MouseDown(new(170,170),MouseButton.Left);window.MouseUp(new(170,170),MouseButton.Left);
            Assert.Equal(new PixelRect(100,100,250,150),state.Region);
        },live);
    });
    [Theory]
    [InlineData(true)] [InlineData(false)]
    public Task HoverClickSelectsCandidateWhileDraggingRemainsManual(bool live)=>ui.Run(()=>
    {
        Run(new(){DetectWindows=true},(window,surface,state)=>
        {
            var calls=0;surface.DetectRegion=(_,_)=>{calls++;return new(100,80,300,200);};
            window.MouseMove(new(200,200));Assert.Equal(new PixelRect(100,80,300,200),state.HoverRegion);
            window.MouseDown(new(200,200),MouseButton.Left);window.MouseUp(new(200,200),MouseButton.Left);
            Assert.Equal(new PixelRect(100,80,300,200),state.Region);Assert.Equal(2,calls);
            state.Region=default;state.HoverRegion=new(100,80,300,200);
            window.MouseDown(new(200,200),MouseButton.Left);window.MouseMove(new(350,350));window.MouseUp(new(350,350),MouseButton.Left);
            Assert.Equal(new PixelRect(200,200,150,150),state.Region);
        },live);
    });
    [Fact]
    public Task FrozenRegionToolCanSelectAnotherWindowWithoutDiscardingTheCurrentRegionOnHover()=>ui.Run(()=>
    {
        Run(new(){DetectWindows=true},(window,surface,state)=>
        {
            var original=new PixelRect(100,100,250,150);state.Region=original;
            var candidate=new PixelRect(500,100,200,150);surface.DetectRegion=(_,_)=>candidate;
            window.MouseMove(new(600,150));
            Assert.Equal(candidate,state.HoverRegion);Assert.Equal(original,state.Region);
            window.MouseDown(new(600,150),MouseButton.Left);window.MouseUp(new(600,150),MouseButton.Left);
            Assert.Equal(candidate,state.Region);
        },live:false);
    });
    [Fact]
    public Task FrozenAnnotationToolsDoNotQueryWindowsOrReplaceTheRegion()=>ui.Run(()=>
    {
        Run(new(){DetectWindows=true},(window,surface,state)=>
        {
            var original=new PixelRect(100,100,250,150);state.Region=original;
            state.Tool=EditorTool.Rectangle;
            var calls=0;surface.DetectRegion=(_,_)=>{calls++;return new(500,100,200,150);};
            window.MouseMove(new(600,150));window.MouseDown(new(600,150),MouseButton.Left);
            window.MouseMove(new(650,200));window.MouseUp(new(650,200),MouseButton.Left);
            Assert.Equal(0,calls);Assert.Equal(original,state.Region);Assert.Single(state.Document.Items);
        },live:false);
    });
    [Fact]
    public Task FrozenControlClickSelectsAnnotationsWithoutChangingTheRegion()=>ui.Run(()=>
    {
        Run(new(){DetectWindows=true},(window,surface,state)=>
        {
            var original=new PixelRect(100,100,250,150);state.Region=original;
            var annotation=state.NewAnnotation([new(550,130),new(650,200)],EditorTool.Rectangle);state.Document.Add(annotation);
            var calls=0;surface.DetectRegion=(_,_)=>{calls++;return new(500,100,200,150);};
            window.MouseDown(new(600,150),MouseButton.Left,RawInputModifiers.Control);
            window.MouseUp(new(600,150),MouseButton.Left,RawInputModifiers.Control);
            Assert.Equal(original,state.Region);Assert.Equal(annotation.Id,state.SelectedId);Assert.Equal(0,calls);
        },live:false);
    });
    [Fact]
    public Task FrozenRegionKeepsMoveAndResizeGesturesWithoutWindowDetection()=>ui.Run(()=>
    {
        Run(new(){DetectWindows=true},(window,surface,state)=>
        {
            state.Region=new(100,100,250,150);
            var calls=0;surface.DetectRegion=(_,_)=>{calls++;return new(50,50,600,400);};
            window.MouseDown(new(150,150),MouseButton.Left);window.MouseMove(new(170,170));window.MouseUp(new(170,170),MouseButton.Left);
            Assert.Equal(new PixelRect(120,120,250,150),state.Region);
            window.MouseDown(new(370,270),MouseButton.Left);window.MouseMove(new(400,300));window.MouseUp(new(400,300),MouseButton.Left);
            Assert.Equal(new PixelRect(120,120,280,180),state.Region);Assert.Equal(0,calls);
        },live:false);
    });
    [Fact]
    public Task FrozenWindowDetectionHonorsActiveMonitorAndControlOptions()=>ui.Run(()=>
    {
        Run(new(){DetectWindows=true,DetectControls=true,RestrictToActiveMonitor=true},(window,surface,state)=>
        {
            surface.ActiveMonitorBounds=new(100,100,200,150);
            surface.DetectRegion=(_,controls)=>{Assert.True(controls);return new(0,0,600,500);};
            window.MouseDown(new(150,150),MouseButton.Left);window.MouseUp(new(150,150),MouseButton.Left);
            Assert.Equal(new PixelRect(100,100,200,150),state.Region);
        },live:false);
    });
    [Fact]
    public Task ActiveMonitorBoundsConstrainLiveDrag()=>ui.Run(()=>
    {
        Run(new(){RestrictToActiveMonitor=true},(window,surface,state)=>
        {
            surface.ActiveMonitorBounds=new(100,100,200,150);
            window.MouseDown(new(150,150),MouseButton.Left);window.MouseMove(new(700,500));window.MouseUp(new(700,500),MouseButton.Left);
            Assert.Equal(new PixelRect(150,150,150,100),state.Region);
        });
    });
    [Theory]
    [InlineData(true)] [InlineData(false)]
    public Task DisabledDetectionDoesNotInvokePlatformCallback(bool live)=>ui.Run(()=>
    {
        Run(new(),(window,surface,state)=>
        {
            var calls=0;surface.DetectRegion=(_,_)=>{calls++;return new(10,10,200,100);};
            window.MouseMove(new(80,70));window.MouseDown(new(80,70),MouseButton.Left);window.MouseUp(new(80,70),MouseButton.Left);
            Assert.Equal(0,calls);Assert.True(state.Region.IsEmpty);
        },live);
    });
    private static void Run(SelectionOptions options,Action<Window,EditorSurface,CaptureEditorState> action,bool live=true)
    {
        var state=new CaptureEditorState();var monitor=new MonitorInfo("test",new(0,0,800,600),1);
        using var image=live?null:ShareVibeX.App.Capture.BitmapExportService.ToBitmap(new(800,600,3200,new byte[800*600*4]));
        var surface=new EditorSurface(state,new DesktopLayout(monitor.Bounds,[monitor]),monitor){IsLiveSelection=live,Image=image,Options=options};
        var window=new Window{Width=800,Height=600,WindowDecorations=WindowDecorations.None,Content=surface};surface.Changed=_=>surface.InvalidateVisual();
        try{window.Show();window.UpdateLayout();action(window,surface,state);}finally{window.Close();}
    }
}
