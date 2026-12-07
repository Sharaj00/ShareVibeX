using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using ShareVibeX.Core.Capture;
using ShareVibeX.Core.Recording;

namespace ShareVibeX.App.Linux;

internal sealed class LinuxVideoInput : IMovableRecordingVideo
{
    private readonly DirectoryInfo directory;
    private readonly string fifo;
    private readonly CancellationTokenSource lifetime;
    public IReadOnlyList<string> Arguments { get; }
    public Task Completion { get; }
    public bool CanMove => false;

    public LinuxVideoInput(LinuxFrameSource source, PixelRect region, int fps, CancellationToken token)
    {
        if (region.IsEmpty || region.Intersect(source.GetMonitors()[0].Bounds) != region)
            throw new ArgumentOutOfRangeException(nameof(region));
        directory = Directory.CreateTempSubdirectory("sharevibex-");
        fifo = Path.Combine(directory.FullName, "video");
        if (LinuxNative.MakeFifo(fifo, 0x180) != 0)
        {
            var error = Marshal.GetLastPInvokeError();
            directory.Delete();
            throw new Win32Exception(error);
        }
        Arguments = CommandInput(region, fps, fifo);
        lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
        Completion = Task.Run(() => PumpAsync(source, region, fps, fifo, lifetime.Token), CancellationToken.None);
    }

    public static IReadOnlyList<string> CommandInput(PixelRect region, int fps, string fifo) =>
        ["-thread_queue_size", "4", "-use_wallclock_as_timestamps", "1", "-f", "rawvideo",
            "-pixel_format", "bgr0", "-video_size", FormattableString.Invariant($"{region.Width}x{region.Height}"),
            "-framerate", fps.ToString(System.Globalization.CultureInfo.InvariantCulture), "-i", fifo];

    private static async Task PumpAsync(LinuxFrameSource source, PixelRect region, int fps, string path, CancellationToken token)
    {
        int fd;
        while ((fd = LinuxNative.OpenWriter(path)) < 0)
        {
            var error = Marshal.GetLastPInvokeError();
            if (error != 6) throw new Win32Exception(error); // ENXIO: FFmpeg has yet to open the reader.
            if (source.Completion.IsCompleted) await RequireSourceAsync(source);
            await Task.Delay(20, token).ConfigureAwait(false);
        }
        using var handle = new SafeFileHandle((nint)fd, ownsHandle: true);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1d / fps));
        var pixels = new byte[checked(region.Width * region.Height * 4)];
        do
        {
            if (source.Completion.IsCompleted) await RequireSourceAsync(source);
            source.CopyRegion(region, pixels);
            for (var offset = 0; offset < pixels.Length;)
            {
                token.ThrowIfCancellationRequested();
                var written = LinuxNative.Write(handle, pixels, offset);
                if (written > 0) { offset += written; continue; }
                var error = Marshal.GetLastPInvokeError();
                if (error == 32) return; // EPIPE: FFmpeg may be finalizing after q or -t.
                if (error != 11 && error != 4) throw new Win32Exception(error);
                await Task.Delay(2, token).ConfigureAwait(false);
            }
        } while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false));
    }

    private static async Task RequireSourceAsync(LinuxFrameSource source)
    {
        await source.Completion.ConfigureAwait(false);
        throw new IOException(Loc.T("The Linux screen capture stream ended."));
    }

    public void Move(PixelRect region) => throw new NotSupportedException();

    public async ValueTask DisposeAsync()
    {
        lifetime.Cancel();
        try { await Completion.ConfigureAwait(false); }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception error) { DiagnosticLog.Write("Linux video input ended: " + error.Message); }
        finally { lifetime.Dispose(); File.Delete(fifo); directory.Delete(); }
    }
}

internal static partial class LinuxNative
{
    public static string ToolPath(string name)
    {
        var bundled = Path.Combine(AppContext.BaseDirectory, "tools", name);
        return File.Exists(bundled) ? bundled : name;
    }

    [LibraryImport("libc", EntryPoint = "mkfifo", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    public static partial int MakeFifo(string path, uint mode);

    [LibraryImport("libc", EntryPoint = "kill", SetLastError = true)]
    public static partial int Signal(int pid, int signal);

    [LibraryImport("libc", EntryPoint = "open", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Open(string path, int flags);

    public static int OpenWriter(string path) => Open(path, 1 | 0x800 | 0x80000);

    [LibraryImport("libc", EntryPoint = "write", SetLastError = true)]
    private static unsafe partial nint Write(SafeFileHandle fd, byte* buffer, nuint count);

    public static unsafe int Write(SafeFileHandle fd, byte[] pixels, int offset)
    {
        fixed (byte* data = pixels) return (int)Write(fd, data + offset, (nuint)(pixels.Length - offset));
    }
}
