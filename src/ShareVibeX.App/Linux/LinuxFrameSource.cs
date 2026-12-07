using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;
using ShareVibeX.Core.Capture;
using ShareVibeX.Core.Platform;

namespace ShareVibeX.App.Linux;

internal sealed class LinuxFrameSource : IDesktopCapture, IAsyncDisposable
{
    private readonly Process process;
    private readonly CancellationTokenSource lifetime = new();
    private readonly Task<string> errors;
    private readonly Task reader;
    private readonly TaskCompletionSource first = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly object gate = new();
    private DesktopSnapshot? snapshot;
    private byte[]? latest;
    public Task Completion => reader;

    private LinuxFrameSource(Process process)
    {
        this.process = process;
        errors = ReadErrorsAsync(process.StandardError);
        reader = ReadAsync();
    }

    public static async Task<LinuxFrameSource?> OpenAsync(bool wayland, int fps, bool cursor, CancellationToken token)
    {
        var executable = Path.Combine(AppContext.BaseDirectory, "sharevibex-capture");
        if (!File.Exists(executable)) throw new FileNotFoundException(Loc.T("The ShareVibeX Linux capture helper is missing."));
        var info = new ProcessStartInfo(executable)
        {
            RedirectStandardOutput = true, RedirectStandardError = true,
            ArgumentList = { wayland ? "wayland" : "x11", fps.ToString(System.Globalization.CultureInfo.InvariantCulture), cursor ? "1" : "0" }
        };
        var source = new LinuxFrameSource(Process.Start(info) ?? throw new IOException(Loc.T("Could not start Linux screen capture.")));
        try
        {
            await source.first.Task.WaitAsync(TimeSpan.FromMinutes(3), token);
            return source;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            await source.DisposeAsync();
            return null;
        }
        catch
        {
            await source.DisposeAsync();
            throw;
        }
    }

    public DesktopSnapshot Fit(double availableWidth, double availableHeight)
    {
        var original = snapshot!;
        var scale = Math.Max(1, Math.Max(original.Bounds.Width / Math.Max(1, availableWidth),
            original.Bounds.Height / Math.Max(1, availableHeight)));
        snapshot = original with { Monitors = [new("Linux capture", original.Bounds, scale)] };
        return snapshot;
    }

    public IReadOnlyList<MonitorInfo> GetMonitors() => snapshot!.Monitors;
    public Task<DesktopSnapshot> CaptureAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(snapshot!);
    }

    public void CopyRegion(PixelRect region, byte[] target)
    {
        var stride = snapshot!.Frame.Stride;
        var rowLength = region.Width * 4;
        lock (gate)
            for (var y = 0; y < region.Height; y++)
                latest!.AsSpan((region.Y + y) * stride + region.X * 4, rowLength).CopyTo(target.AsSpan(y * rowLength));
    }

    private async Task ReadAsync()
    {
        var output = process.StandardOutput.BaseStream;
        var token = lifetime.Token;
        try
        {
            var header = new byte[8];
            await output.ReadExactlyAsync(header, token).ConfigureAwait(false);
            var width = BinaryPrimitives.ReadInt32LittleEndian(header);
            var height = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4));
            if (width <= 0 || height <= 0 || (long)width * height > 33_554_432)
                throw new InvalidDataException(Loc.T("Invalid Linux capture dimensions."));
            var stride = width * 4;
            var input = new byte[stride * height];
            await output.ReadExactlyAsync(input, token).ConfigureAwait(false);
            latest = input;
            var pixels = (byte[])input.Clone();
            for (var index = 3; index < pixels.Length; index += 4) pixels[index] = 255;
            var bounds = new PixelRect(0, 0, width, height);
            snapshot = new(bounds, [new("Linux capture", bounds, 1)], new(width, height, stride, pixels));
            first.TrySetResult();
            input = new byte[pixels.Length];
            while (true)
            {
                await output.ReadExactlyAsync(input, token).ConfigureAwait(false);
                lock (gate) (input, latest) = (latest!, input);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception failure)
        {
            if (failure is EndOfStreamException)
            {
                await process.WaitForExitAsync(token).ConfigureAwait(false);
                if (process.ExitCode == 3 && first.TrySetCanceled()) return;
                var detail = (await errors.ConfigureAwait(false)).Trim();
                failure = new IOException(detail.Length == 0 ? Loc.T("The Linux screen capture stream ended.") : detail);
            }
            if (!first.TrySetException(failure)) throw failure;
        }
        finally { first.TrySetCanceled(token); }
    }

    private static async Task<string> ReadErrorsAsync(StreamReader reader)
    {
        var messages = new StringBuilder();
        var buffer = new char[1024];
        int count;
        while ((count = await reader.ReadAsync(buffer).ConfigureAwait(false)) > 0)
        {
            messages.Append(buffer, 0, count);
            if (messages.Length > 8192) messages.Remove(0, messages.Length - 8192);
        }
        return messages.ToString();
    }

    public async ValueTask DisposeAsync()
    {
        lifetime.Cancel();
        try
        {
            if (!process.HasExited) LinuxNative.Signal(process.Id, 15);
            process.StandardOutput.Dispose();
            try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false); }
            catch (TimeoutException) { if (!process.HasExited) process.Kill(true); await process.WaitForExitAsync().ConfigureAwait(false); }
            try { await reader.ConfigureAwait(false); }
            catch (Exception error) when (error is IOException or ObjectDisposedException or OperationCanceledException) { }
            await errors.ConfigureAwait(false);
        }
        finally { process.Dispose(); lifetime.Dispose(); }
    }
}
