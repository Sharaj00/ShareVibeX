namespace ShareVibeX.Core.IO;

public static class PortablePaths
{
    public static string BaseDirectory {get;}=OperatingSystem.IsLinux() &&
        Environment.GetEnvironmentVariable("SHAREVIBEX_HOME") is { Length: > 0 } home && Path.IsPathFullyQualified(home)
        ? home : Resolve(AppContext.BaseDirectory,Environment.ProcessPath);

    private static string Resolve(string assemblyDirectory,string? processPath)
    {
        var directory=Path.TrimEndingDirectorySeparator(assemblyDirectory);
        var processDirectory=Path.GetDirectoryName(processPath);
        return processDirectory is not null&&string.Equals(directory,Path.Combine(processDirectory,"libs"),StringComparison.OrdinalIgnoreCase)
            ?processDirectory:assemblyDirectory;
    }
}
