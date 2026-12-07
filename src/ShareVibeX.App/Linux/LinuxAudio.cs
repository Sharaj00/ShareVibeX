using System.Diagnostics;
using System.Text.Json;
using ShareVibeX.App.Recording;
using ShareVibeX.Core.Playback;
using ShareVibeX.Core.Recording;

namespace ShareVibeX.App.Linux;

internal sealed class LinuxRecordingAudio : IRecordingAudioFactory
{
    public Task<IRecordingAudioSource> OpenAsync(RecordingOptions options, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return Task.FromResult<IRecordingAudioSource>(Describe(options));
    }

    public static (IReadOnlyList<string> Arguments, string StreamMap) CommandInput(RecordingOptions options)
    {
        var source = Describe(options);
        return (source.Arguments, source.StreamMap);
    }

    private static Source Describe(RecordingOptions options)
    {
        var playback = options.PlaybackDeviceId is null ? "@DEFAULT_MONITOR@" : options.PlaybackDeviceId + ".monitor";
        var microphone = options.MicrophoneDeviceId ?? "@DEFAULT_SOURCE@";
        static string[] Input(string name) => ["-thread_queue_size", "128", "-probesize", "32", "-analyzeduration", "100000",
            "-f", "pulse", "-i", name];
        return options.AudioSource switch
        {
            AudioSource.System => new Source(Input(playback)),
            AudioSource.Microphone => new Source(Input(microphone)),
            AudioSource.SystemAndMicrophone => new Source(
                [..Input(playback), ..Input(microphone), "-filter_complex", "[1:a:0][2:a:0]amix=inputs=2:duration=longest[mix]"], "[mix]"),
            _ => throw new NotSupportedException(Loc.T("Select a Linux audio source in Video settings."))
        };
    }

    public async Task<IReadOnlyList<RecordingAudioDevice>> GetDevicesAsync(CancellationToken token)
    {
        var runner = new ProcessCommandRunner(TimeSpan.FromSeconds(3));
        var devices = new List<RecordingAudioDevice>();
        foreach (var (kind, plural, singular) in new[]
        {
            (RecordingAudioDeviceKind.Playback, "sinks", "sink"),
            (RecordingAudioDeviceKind.Microphone, "sources", "source")
        })
        {
            var executable = LinuxNative.ToolPath("pactl");
            var result = await runner.RunAsync(executable, ["--format=json", "list", plural], token);
            var preferred = await runner.RunAsync(executable, ["get-default-" + singular], token);
            if (result.ExitCode != 0 || preferred.ExitCode != 0)
                throw new IOException(Loc.T("Could not read the PipeWire/PulseAudio devices."));
            using var json = JsonDocument.Parse(result.StandardOutput);
            foreach (var device in json.RootElement.EnumerateArray())
            {
                var name = device.GetProperty("name").GetString();
                if (string.IsNullOrEmpty(name) || kind == RecordingAudioDeviceKind.Microphone && name.EndsWith(".monitor", StringComparison.Ordinal))
                    continue;
                var description = device.TryGetProperty("description", out var label) ? label.GetString() : null;
                devices.Add(new(name, description ?? name, kind, name == preferred.StandardOutput.Trim()));
            }
        }
        return devices;
    }

    private sealed record Source(IReadOnlyList<string> Arguments, string StreamMap = "1:a:0") : IRecordingAudioSource
    {
        public Task Completion { get; } = new TaskCompletionSource().Task;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

internal sealed class LinuxPreviewAudio : IPreviewAudioOutputFactory
{
    public Task<IPreviewAudioOutput> OpenAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var info = new ProcessStartInfo(LinuxNative.ToolPath("pacat"))
        {
            RedirectStandardInput = true, RedirectStandardError = true,
            ArgumentList = { "--playback", "--raw", "--format=float32le", "--rate=48000", "--channels=2", "--latency-msec=40" }
        };
        var process = Process.Start(info) ?? throw new IOException(Loc.T("Could not open Linux audio playback."));
        return Task.FromResult<IPreviewAudioOutput>(new Output(process));
    }

    private sealed class Output : IPreviewAudioOutput
    {
        private readonly Process process;
        private readonly Stream input;
        private long bytes, started;
        private volatile bool closing;
        public Task Failure { get; }
        public TimeSpan Position
        {
            get
            {
                var stamp = Volatile.Read(ref started);
                if (stamp == 0) return TimeSpan.Zero;
                var submitted = TimeSpan.FromSeconds(Volatile.Read(ref bytes) / (48000d * 8));
                var elapsed = Stopwatch.GetElapsedTime(stamp) - TimeSpan.FromMilliseconds(40);
                return elapsed < TimeSpan.Zero ? TimeSpan.Zero : elapsed < submitted ? elapsed : submitted;
            }
        }

        public Output(Process process)
        {
            this.process = process;
            input = process.StandardInput.BaseStream;
            Failure = ObserveAsync();
        }

        private async Task ObserveAsync()
        {
            var details = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync().ConfigureAwait(false);
            var error = await details.ConfigureAwait(false);
            if (process.ExitCode != 0 || !closing) throw new IOException(Loc.T("Linux audio playback stopped. ") + error.Trim());
        }

        public void Start() { }

        public async Task WriteAsync(ReadOnlyMemory<byte> pcm, CancellationToken token)
        {
            Interlocked.CompareExchange(ref started, Stopwatch.GetTimestamp(), 0);
            await input.WriteAsync(pcm, token).ConfigureAwait(false);
            Interlocked.Add(ref bytes, pcm.Length);
        }

        public async Task DrainAsync(CancellationToken token)
        {
            closing = true;
            await input.DisposeAsync().ConfigureAwait(false);
            await Failure.WaitAsync(TimeSpan.FromSeconds(5), token).ConfigureAwait(false);
        }

        public async ValueTask DisposeAsync()
        {
            closing = true;
            try
            {
                if (!process.HasExited) process.Kill();
                try { await Failure.ConfigureAwait(false); } catch (IOException) { }
            }
            finally { process.Dispose(); }
        }
    }
}
