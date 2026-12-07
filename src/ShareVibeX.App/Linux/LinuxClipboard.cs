using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;

namespace ShareVibeX.App.Linux;

internal static class LinuxClipboard
{
    public static async Task CopyFileAsync(TopLevel owner, string path, CancellationToken token)
    {
        var clipboard = owner.Clipboard ?? throw new IOException(Loc.T("The clipboard is unavailable. Try again."));
        var item = await owner.StorageProvider.TryGetFileFromPathAsync(path);
        token.ThrowIfCancellationRequested();
        if (item is null) throw new FileNotFoundException(Loc.T("The exported video is unavailable."), path);
        await clipboard.SetFileAsync(item);
        await clipboard.FlushAsync();
    }
}
