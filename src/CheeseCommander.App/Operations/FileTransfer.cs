using System.Text;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;

namespace CheeseCommander.App.Operations;

/// <summary>
/// Files on their way to or from other places, by clipboard or by dragging. Whether they were cut is not a part of the
/// systems' file format: each file manager adds its own mark, and this reads and writes those.
/// </summary>
internal static class FileTransfer
{
    /// <summary>Windows: four bytes, a DROPEFFECT.</summary>
    private static readonly DataFormat<byte[]> DropEffect = DataFormat.CreateBytesPlatformFormat("Preferred DropEffect");

    /// <summary>GNOME and most others on Linux: <c>cut</c> or <c>copy</c>, then a URI per line.</summary>
    private static readonly DataFormat<byte[]> GnomeFiles = DataFormat.CreateBytesPlatformFormat("x-special/gnome-copied-files");

    /// <summary>KDE: <c>1</c> when cut.</summary>
    private static readonly DataFormat<byte[]> KdeCut = DataFormat.CreateBytesPlatformFormat("application/x-kde-cutselection");

    /// <summary>macOS has no cut files; this is only for the app itself.</summary>
    private static readonly DataFormat<byte[]> OwnCut = DataFormat.CreateBytesApplicationFormat("cut-files");

    private const byte EffectCopy = 1;
    private const byte EffectMove = 2;

    /// <returns>The data, and how many of the paths are in it: what does not exist any more, or is a broken link, is not.</returns>
    public static async Task<(DataTransfer Data, int Count)> CreateAsync(TopLevel owner, IReadOnlyList<string> paths, bool? cut = null)
    {
        var data = new DataTransfer();
        var added = new List<string>();
        foreach (var path in paths)
        {
            IStorageItem? file = Directory.Exists(path)
                ? await owner.StorageProvider.TryGetFolderFromPathAsync(path)
                : await owner.StorageProvider.TryGetFileFromPathAsync(path);
            if (file is null) continue;
            data.Add(DataTransferItem.CreateFile(file));
            added.Add(path);
        }
        if (cut is { } isCut && added.Count > 0) Mark(data.Items[0], added, isCut);
        return (data, added.Count);
    }

    /// <summary>The local files on the clipboard, none when it holds something else.</summary>
    public static async Task<(IReadOnlyList<string> Paths, bool IsCut)> ReadAsync(IClipboard clipboard)
    {
        using var data = await clipboard.TryGetDataAsync();
        if (data is null) return ([], false);

        var files = await data.TryGetFilesAsync() ?? [];
        var paths = LocalPaths(files);
        var gnome = await TextAsync(data, GnomeFiles);
        if (paths.Count == 0 && gnome is not null) paths = PathsOfGnome(gnome);
        var isCut = gnome?.StartsWith("cut", StringComparison.Ordinal) == true
            || await TextAsync(data, KdeCut) is ['1', ..]
            || await data.TryGetValueAsync(OwnCut) is not null
            || (await data.TryGetValueAsync(DropEffect) is [var effect, ..] && (effect & (EffectCopy | EffectMove)) == EffectMove);
        return (paths, isCut);
    }

    public static IReadOnlyList<string> LocalPaths(IEnumerable<IStorageItem>? files) =>
        [.. (files ?? []).Select(f => f.TryGetLocalPath()).OfType<string>()];

    internal static string GnomeText(IEnumerable<string> paths, bool cut) =>
        string.Join('\n', paths.Select(ToUri).Prepend(cut ? "cut" : "copy"));

    internal static IReadOnlyList<string> PathsOfGnome(string text) =>
        [.. text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Skip(1)
            .Select(line => Uri.TryCreate(line, UriKind.Absolute, out var uri) && uri.IsFile ? Uri.UnescapeDataString(uri.AbsolutePath) : null)
            .OfType<string>()];

    private static void Mark(DataTransferItem item, List<string> paths, bool cut)
    {
        if (OperatingSystem.IsWindows())
        {
            item.Set(DropEffect, [cut ? EffectMove : EffectCopy, 0, 0, 0]);
        }
        else if (OperatingSystem.IsLinux())
        {
            item.Set(GnomeFiles, Encoding.UTF8.GetBytes(GnomeText(paths, cut)));
            if (cut) item.Set(KdeCut, "1"u8.ToArray());
        }
        else if (cut)
        {
            item.Set(OwnCut, [1]);
        }
    }

    /// <summary>Not through <see cref="Uri"/>: it leaves some characters that are allowed in names as they are.</summary>
    private static string ToUri(string path) => "file://" + string.Join('/', path.Split('/').Select(Uri.EscapeDataString));

    private static async Task<string?> TextAsync(IAsyncDataTransfer data, DataFormat<byte[]> format) =>
        await data.TryGetValueAsync(format) is { } bytes ? Encoding.UTF8.GetString(bytes) : null;
}
