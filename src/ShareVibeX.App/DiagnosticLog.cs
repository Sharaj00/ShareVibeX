namespace ShareVibeX.App;

internal static class DiagnosticLog
{
    private static readonly object Gate = new();
    public static string? DirectoryPath { get; set; }
    public static volatile bool Verbose;
    private const string FileName = "diagnostic.log";
    public static void Write(string message)
    {
        if (Verbose) Append(message);
    }
    public static void Error(string message) => Append("ERROR " + message);

    public static string Read()
    {
        if (DirectoryPath is not { } directory) return "";
        lock (Gate)
        {
            try { return File.ReadAllText(Path.Combine(directory,FileName)); }
            catch (FileNotFoundException) { return ""; }
            catch (DirectoryNotFoundException) { return ""; }
        }
    }

    private static void Append(string message)
    {
        if (DirectoryPath is not { } directory) return;
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(directory);
                var path = Path.Combine(directory,FileName);
                if (File.Exists(path) && new FileInfo(path).Length > 128*1024)
                    File.Move(path,Path.Combine(directory,"diagnostic.previous.log"),overwrite:true);
                File.AppendAllText(path,$"{DateTimeOffset.Now:O} {message}{Environment.NewLine}");
            }
        }
        catch { /* Diagnostics must never prevent capture or settings recovery. */ }
    }
}
