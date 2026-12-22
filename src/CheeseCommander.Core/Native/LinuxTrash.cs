using System.Globalization;
using System.Text;

namespace CheeseCommander.Core.Native;

/// <summary>
/// The freedesktop.org trash, shared with the desktop's own file manager: <c>files/</c> holds the entries, <c>info/</c>
/// where each came from. Other disks have a trash of their own at their top.
/// </summary>
internal sealed class LinuxTrash(string homeTrash) : ITrash
{
    private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    public static string HomeTrash
    {
        get
        {
            // In a Flatpak, XDG_DATA_HOME is a folder of the app's own, with a trash nobody would look in.
            var data = Environment.GetEnvironmentVariable(Flatpak.Inside ? "HOST_XDG_DATA_HOME" : "XDG_DATA_HOME");
            return Path.IsPathRooted(data)
                ? Path.Join(data, "Trash")
                : Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share", "Trash");
        }
    }

    public void Put(string path)
    {
        if (Flatpak.Inside) path = Flatpak.UsualPath(path);
        if (TryPut(path, homeTrash, path)) return;

        var top = TopFolder(path);
        if (!TryPut(path, DiskTrash(top), Path.GetRelativePath(top, path)))
        {
            throw new IOException("This disk has no trash.");
        }
    }

    /// <returns>False when the trash is on another disk.</returns>
    private static bool TryPut(string path, string trash, string origin)
    {
        var files = Path.Join(trash, "files");
        var infos = Path.Join(trash, "info");
        CreatePrivate(files);
        CreatePrivate(infos);

        var (name, info) = Reserve(infos, files, Path.GetFileName(path), origin);
        var moved = false;
        try
        {
            moved = Rename.TryRename(path, Path.Join(files, name), replace: false);
            return moved;
        }
        finally
        {
            if (!moved) File.Delete(info);
        }
    }

    /// <summary>Creating the info file takes the name, also against other programs.</summary>
    private static (string Name, string Info) Reserve(string infos, string files, string name, string origin)
    {
        var text = $"""
            [Trash Info]
            Path={Uri.EscapeDataString(origin).Replace("%2F", "/", StringComparison.Ordinal)}
            DeletionDate={DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)}

            """;
        for (var i = 1; ; i++)
        {
            var candidate = i == 1 ? name : $"{Path.GetFileNameWithoutExtension(name)}.{i}{Path.GetExtension(name)}";
            var info = Path.Join(infos, candidate + ".trashinfo");
            if (File.Exists(info) || Path.Exists(Path.Join(files, candidate))) continue;
            try
            {
                using var stream = new FileStream(info, FileMode.CreateNew, FileAccess.Write);
                stream.Write(Encoding.UTF8.GetBytes(text));
                return (candidate, info);
            }
            catch (IOException) when (File.Exists(info))
            {
                // Another program was faster.
            }
        }
    }

    private static string DiskTrash(string top)
    {
        var user = Unix.UserId().ToString(CultureInfo.InvariantCulture);
        var shared = new DirectoryInfo(Path.Join(top, ".Trash"));
        // The specification's checks: others could otherwise read or redirect what is put there.
        if (shared is { Exists: true, LinkTarget: null }
            && !OperatingSystem.IsWindows()
            && File.GetUnixFileMode(shared.FullName).HasFlag(UnixFileMode.StickyBit))
        {
            return Path.Join(shared.FullName, user);
        }
        var own = new DirectoryInfo(Path.Join(top, $".Trash-{user}"));
        return own.LinkTarget is null ? own.FullName : throw new IOException("The disk's trash is a link and is not used.");
    }

    private static string TopFolder(string path)
    {
        var folder = Path.GetDirectoryName(path) ?? path;
        var disk = Unix.Device(folder);
        while (Path.GetDirectoryName(folder) is { } above && Unix.Device(above) == disk) folder = above;
        return folder;
    }

    private static void CreatePrivate(string path)
    {
        if (!OperatingSystem.IsWindows()) Directory.CreateDirectory(path, Private);
    }
}
