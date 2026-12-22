using CheeseCommander.Core.Files;
using CheeseCommander.Core.Native;

namespace CheeseCommander.Core.Places;

/// <summary>Finds the drives. A Unix system mounts dozens of things; only those a person would look for are listed.</summary>
public static class Drives
{
    /// <summary>A network drive whose server is gone can block for minutes.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(1);

    private static readonly string[] MountFolders = ["/media/", "/run/media/", "/mnt/", "/Volumes/"];

    public static async Task<IReadOnlyList<Drive>> ListAsync()
    {
        var drives = await Task.Run(DriveInfo.GetDrives);
        var listed = drives.Where(d => OperatingSystem.IsWindows() || IsOfInterest(d.Name)).DistinctBy(d => d.Name);
        // A Flatpak's /home is always a mount, also when it is only a folder of the system's disk.
        if (Flatpak.Inside && Unix.Device("/home") == Unix.Device(Flatpak.SystemDisk)) listed = listed.Where(d => d.Name != "/home");
        return [.. (await Task.WhenAll(listed.Select(ReadAsync))).OfType<Drive>().OrderBy(d => d.Root.Path, StringComparer.Ordinal)];
    }

    /// <summary>For Unix: the root, a home on its own disk, and what is mounted where users mount things.</summary>
    internal static bool IsOfInterest(string mount) =>
        mount is "/" or "/home" || (Array.Exists(MountFolders, f => mount.Length > f.Length && mount.StartsWith(f, StringComparison.Ordinal)));

    private static async Task<Drive?> ReadAsync(DriveInfo info)
    {
        var root = EntryPath.Local(info.Name == "/" ? Flatpak.Root : info.Name);
        if (info.Name == "/") info = new DriveInfo(Flatpak.SystemDisk);
        try
        {
            return await Task.Run(() => Read(info, root)).WaitAsync(Patience);
        }
        catch (TimeoutException)
        {
            return new Drive(NameOf(root, null), root, null);
        }
    }

    /// <returns>Null for a drive with nothing in it, such as an empty card reader.</returns>
    private static Drive? Read(DriveInfo info, EntryPath root)
    {
        try
        {
            if (!info.IsReady) return null;
            var label = OperatingSystem.IsWindows() ? info.VolumeLabel : null;
            return new Drive(NameOf(root, label), root, info.TotalSize > 0 ? new DiskSpace(info.AvailableFreeSpace, info.TotalSize) : null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string NameOf(EntryPath root, string? label) =>
        root.Path == Flatpak.Root && !OperatingSystem.IsWindows() ? "File system"
        : OperatingSystem.IsWindows() ? (string.IsNullOrEmpty(label) ? root.Path : $"{root.Path} {label}")
        : root.Path == "/home" ? root.Path
        : root.Name;
}
