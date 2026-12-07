using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using RapidOcrNet;
using ShareVibeX.Core.Capture;
using ShareVibeX.Core.IO;
using ShareVibeX.Core.Settings;
using SkiaSharp;

namespace ShareVibeX.App.Ocr;

public sealed class OcrService
{
    public static OcrService Shared { get; } = new();
    public static string DefaultModelDirectory => Path.Combine(PortablePaths.BaseDirectory, "ocr", "ppocrv6-small");
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(10) };
    static OcrService()
    {
        // The model CDN rejects requests with an empty User-Agent.
        Client.DefaultRequestHeaders.UserAgent.ParseAdd("ShareVibeX/" + (typeof(OcrService).Assembly.GetName().Version?.ToString(3) ?? "1.0.0"));
    }
    private readonly SemaphoreSlim installation = new(1);
    internal sealed record Artifact(string Name, string Route, string Sha256);
    internal static readonly Artifact[] Artifacts =
    [
        new("PP-OCRv6_det_small.onnx", "onnx/PP-OCRv6/det/PP-OCRv6_det_small.onnx", "090f04abcd9d9a7498bc4ebf677e4cb9bdce1fe4197ddb7e529f1ef44e1ff94f"),
        new("PP-OCRv6_rec_small.onnx", "onnx/PP-OCRv6/rec/PP-OCRv6_rec_small.onnx", "6f327246b50388f3c176ae304bd95767ea6dc0c9ae92153ef8cbe210b3c14884"),
        new("ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx", "onnx/PP-OCRv5/cls/ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx", "54379ae5174d026780215fc748a7f31910dee36818e63d49e17dc598ecc82df7"),
        new("ppocrv6_dict.txt", "paddle/PP-OCRv6/rec/PP-OCRv6_rec_small/ppocrv6_dict.txt", "b5f2bfe2bdd9448429e3e82b51c789775d9b42f2403d082b00662eb77e401c5d")
    ];
    private static readonly Artifact CyrillicRecognizer = new("cyrillic_PP-OCRv5_rec_mobile.onnx",
        "onnx/PP-OCRv5/rec/cyrillic_PP-OCRv5_rec_mobile.onnx", "90f761b4bfcce0c8c561c0cb5c887b0971d3ec01c32164bdf7374a35b0982711");
    private static readonly Artifact CyrillicDictionary = new("ppocrv5_cyrillic_dict.txt",
        "paddle/PP-OCRv5/rec/cyrillic_PP-OCRv5_rec_mobile/ppocrv5_cyrillic_dict.txt", "db40aa52ceb112055be80c694afdf655d5d2c4f7873704524cc16a447ca913ba");

    internal static IReadOnlyList<Artifact> RequiredArtifacts(OcrOptions options) => OcrLanguages.Get(options.Language).UsesCyrillicModel
        ? [Artifacts[0], CyrillicRecognizer, Artifacts[2], CyrillicDictionary] : Artifacts;

    public static string ResolveDirectory(OcrOptions options) => string.IsNullOrWhiteSpace(options.ModelDirectory)
        ? DefaultModelDirectory : Path.GetFullPath(options.ModelDirectory, PortablePaths.BaseDirectory);

    public static bool IsInstalled(OcrOptions options)
    {
        try { return RequiredArtifacts(options).All(file => new FileInfo(Path.Combine(ResolveDirectory(options), file.Name)) is { Exists: true, Length: > 0 }); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return false; }
    }

    public Task<string> InstallAsync(CancellationToken token) => InstallAsync(DefaultModelDirectory, Client, Artifacts, token);
    public Task<string> InstallAsync(OcrOptions options, CancellationToken token)
    {
        options.Validate();
        return InstallAsync(DefaultModelDirectory, Client, RequiredArtifacts(options), token);
    }

    internal async Task<string> InstallAsync(string directory, HttpClient client, IReadOnlyList<Artifact> artifacts, CancellationToken token)
    {
        await installation.WaitAsync(token);
        string? staging = null;
        try
        {
            Directory.CreateDirectory(directory);
            staging = Path.Combine(directory, ".install-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            foreach (var artifact in artifacts)
            {
                var destination = Path.Combine(staging, artifact.Name);
                using var response = await client.GetAsync("https://www.modelscope.cn/models/RapidAI/RapidOCR/resolve/v3.10.0/" + artifact.Route,
                    HttpCompletionOption.ResponseHeadersRead, token);
                if (!response.IsSuccessStatusCode)
                    throw new HttpRequestException(Loc.F("OCR download failed: {0} (HTTP {1}).", artifact.Name, (int)response.StatusCode));
                await using (var input = await response.Content.ReadAsStreamAsync(token))
                await using (var output = File.Create(destination))
                {
                    var buffer = new byte[81920];
                    long total = 0;
                    int count;
                    while ((count = await input.ReadAsync(buffer, token)) != 0)
                    {
                        total += count;
                        if (total > 256L * 1024 * 1024) throw new InvalidDataException(Loc.T("The OCR model download is too large."));
                        await output.WriteAsync(buffer.AsMemory(0, count), token);
                    }
                }
                await VerifyAsync(destination, artifact.Sha256, token);
            }
            token.ThrowIfCancellationRequested();
            // Publish only after every download has passed integrity verification.
            foreach (var artifact in artifacts)
                File.Move(Path.Combine(staging, artifact.Name), Path.Combine(directory, artifact.Name), true);
            return directory;
        }
        finally
        {
            try { if (staging is not null) Directory.Delete(staging, true); }
            finally { installation.Release(); }
        }
    }

    private static async Task VerifyAsync(string path, string expected, CancellationToken token)
    {
        await using var stream = File.OpenRead(path);
        var actual = Convert.ToHexString(await SHA256.HashDataAsync(stream, token));
        if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(Loc.F("OCR model verification failed: {0}", Path.GetFileName(path)));
    }

    private static RapidOcr Load(OcrOptions options)
    {
        options.Validate();
        if (!IsInstalled(options)) throw new InvalidOperationException(Loc.F("Install OCR models for {0} in Settings → OCR first.", OcrLanguages.Get(options.Language)));
        var directory = ResolveDirectory(options);
        var artifacts = RequiredArtifacts(options);
        var engine = new RapidOcr();
        try
        {
            engine.InitModels(RapidOcrModelSet.PPOCRv6Small with
            {
                DetModelPath = Path.Combine(directory, artifacts[0].Name),
                RecModelPath = Path.Combine(directory, artifacts[1].Name),
                ClsModelPath = Path.Combine(directory, artifacts[2].Name),
                KeysPath = Path.Combine(directory, artifacts[3].Name)
            }, numThread: Math.Clamp(Environment.ProcessorCount / 2, 1, 4));
            return engine;
        }
        catch { engine.Dispose(); throw; }
    }

    public Task<string> RecognizeAsync(CapturedFrame frame, OcrOptions options, CancellationToken token) => Task.Run(() =>
    {
        token.ThrowIfCancellationRequested();
        using var engine = Load(options);
        token.ThrowIfCancellationRequested();
        using var bitmap = new SKBitmap(frame.Width, frame.Height, SKColorType.Bgra8888, SKAlphaType.Opaque);
        for (var y = 0; y < frame.Height; y++)
            Marshal.Copy(frame.Bgra32, checked(y * frame.Stride), bitmap.GetPixels() + y * bitmap.RowBytes, checked(frame.Width * 4));
        var result = engine.Detect(bitmap, RapidOcrOptions.PPOCRv6 with
        {
            TextScore = (float)options.MinimumConfidence,
            DoAngle = options.DetectOrientation
        }, cancellationToken: token);
        token.ThrowIfCancellationRequested();
        return FormatText(result.TextBlocks.Select(block => block.Text), options.PreserveLineBreaks);
    }, token);

    internal static string FormatText(IEnumerable<string> lines, bool preserveLineBreaks) =>
        string.Join(preserveLineBreaks ? Environment.NewLine : " ", lines.Select(line => line.Trim()).Where(line => line.Length > 0));

    public async Task TestAsync(OcrOptions options, CancellationToken token)
    {
        options.Validate();
        var directory = ResolveDirectory(options);
        var sample = OcrLanguages.Get(options.Language).UsesCyrillicModel ? "Привет мир 123" : "RapidOCR 123";
        foreach (var artifact in RequiredArtifacts(options))
            await VerifyAsync(Path.Combine(directory, artifact.Name), artifact.Sha256, token);
        var frame = await Task.Run(() =>
        {
            using var bitmap = new SKBitmap(800, 160, SKColorType.Bgra8888, SKAlphaType.Opaque);
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(SKColors.White);
            using var font = new SKFont(SKTypeface.Default, 48);
            using var paint = new SKPaint { Color = SKColors.Black, IsAntialias = true };
            canvas.DrawText(sample, 24, 90, font, paint);
            var pixels = new byte[bitmap.ByteCount];
            Marshal.Copy(bitmap.GetPixels(), pixels, 0, pixels.Length);
            return new CapturedFrame(bitmap.Width, bitmap.Height, bitmap.RowBytes, pixels);
        }, token);
        var text = await RecognizeAsync(frame, options with { MinimumConfidence = 0.5 }, token);
        if (!string.Concat(text.Where(char.IsLetterOrDigit)).Equals(string.Concat(sample.Where(char.IsLetterOrDigit)), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(Loc.T("The OCR test did not recognize the sample text. Check the model files."));
    }
}
