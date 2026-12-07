using System.IO.Pipes;
using ShareVibeX.Core.Capture;
using ShareVibeX.Platform.Windows.Capture;
using ShareVibeX.Platform.Windows.Recording;

namespace ShareVibeX.App.Tests;

public sealed class WindowsMovableRecordingVideoTests
{
    [Fact]
    public async Task MissedCaptureIntervalsDoNotCloseVideoPipe()
    {
        var region = new PixelRect(0, 0, 16, 16);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var source = new StallingRegionSession();
        await using var video = new WindowsMovableRecordingVideo(region, new("screen", region, 1),
            new() { FrameRate = 30 }, deadline.Token, source);
        var args = video.Arguments.ToArray();
        var timestamps = Array.IndexOf(args, "-use_wallclock_as_timestamps");
        Assert.InRange(timestamps, 0, Array.IndexOf(args, "-i") - 2);
        Assert.Equal("1", args[timestamps + 1]);
        var pipeName = args[^1][@"\\.\pipe\".Length..];
        using var reader = new NamedPipeClientStream(".", pipeName, PipeDirection.In, PipeOptions.Asynchronous);
        await reader.ConnectAsync(deadline.Token);
        var frame = new byte[region.Width * region.Height * 4];

        await reader.ReadExactlyAsync(frame, deadline.Token);
        Assert.Equal(2, frame[0]);
        await reader.ReadExactlyAsync(frame, deadline.Token);
        Assert.Equal(3, frame[0]);
        await reader.ReadExactlyAsync(frame, deadline.Token);
        Assert.Equal(4, frame[0]);
        Assert.False(video.Completion.IsCompleted);
    }

    private sealed class StallingRegionSession : IWgcRegionSession
    {
        private int reads;
        public event Action? FrameArrived { add { } remove { } }
        public void Start(bool captureCursor) { }
        public WgcMonitorFrame? TryReadFrame(CancellationToken cancellationToken) => throw new NotSupportedException();

        public bool TryCopyRegion(PixelRect region, byte[] destination, CancellationToken token)
        {
            if (++reads == 3 && token.WaitHandle.WaitOne(TimeSpan.FromMilliseconds(2250)))
                token.ThrowIfCancellationRequested();
            Array.Fill(destination, (byte)reads);
            return true;
        }

        public void Dispose() { }
    }
}
