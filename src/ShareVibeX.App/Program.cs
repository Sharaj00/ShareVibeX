using Avalonia;

namespace ShareVibeX.App;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        DiagnosticLog.DirectoryPath = ShareVibeX.Core.IO.PortablePaths.BaseDirectory;
        DiagnosticLog.Verbose = args.Contains("--diagnostics");
        AppDomain.CurrentDomain.UnhandledException += (_,e) => DiagnosticLog.Error("Unhandled: " + e.ExceptionObject);
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
    {
        var builder = AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();
#if WINDOWS
        return builder;
#else
        if (!Linux.LinuxDesktop.IsWayland) return builder;
        builder.With(new WaylandPlatformOptions { AppId = "sharevibex" });
        return string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DISPLAY"))
            ? builder.UseWayland() : builder.UseWaylandWithFallback();
#endif
    }
}
