using CheeseCommander.Core.Native;

namespace CheeseCommander.Core.Files;

/// <summary>A change of permissions: only what the user touched, so that files with different ones keep the rest.</summary>
public sealed record PermissionChange(UnixFileMode Add, UnixFileMode Remove)
{
    private const UnixFileMode Execute = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

    public bool IsNothing => Add == 0 && Remove == 0;

    /// <param name="isBelow">
    /// The entry is in a folder that was changed. A file there does not become a program because its folder may be entered.
    /// </param>
    public UnixFileMode Apply(UnixFileMode mode, bool isFolder, bool isBelow)
    {
        var add = isBelow && !isFolder && (mode & Execute) == 0 ? Add & ~Execute : Add;
        return (mode | add) & ~Remove;
    }
}

/// <summary>Who may do what with a file, on Linux and macOS.</summary>
public static class Permissions
{
    private static readonly EnumerationOptions Everything = new() { AttributesToSkip = 0, IgnoreInaccessible = false };

    /// <summary>The names, or the numbers of who has no name here; null when they cannot be read.</summary>
    public static (string User, string Group)? OwnerOf(EntryPath path) => OperatingSystem.IsWindows() ? null : Unix.OwnerOf(path.Path);

    /// <param name="everythingBelow">Also what is in the folders. Links in them are left alone: they can lead anywhere.</param>
    /// <returns>What could not be changed.</returns>
    public static IReadOnlyList<(EntryPath Path, string Problem)> Change(
        IEnumerable<EntryPath> paths, PermissionChange change, bool everythingBelow, CancellationToken cancellationToken = default)
    {
        if (OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var problems = new List<(EntryPath, string)>();
        foreach (var path in paths) Change(path, Directory.Exists(path.Path), isBelow: false);
        return problems;

        void Change(EntryPath path, bool isFolder, bool isBelow)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (OperatingSystem.IsWindows()) return;
            try
            {
                var mode = File.GetUnixFileMode(path.Path);
                var changed = change.Apply(mode, isFolder, isBelow);
                // What opens a folder comes before its content, and what closes it after.
                if ((mode | changed) != mode) File.SetUnixFileMode(path.Path, mode | changed);
                if (isFolder && everythingBelow)
                {
                    foreach (var info in new DirectoryInfo(path.Path).EnumerateFileSystemInfos("*", Everything))
                    {
                        if (info.LinkTarget is null) Change(path.Child(info.Name), info is DirectoryInfo, isBelow: true);
                    }
                }
                if ((mode | changed) != changed) File.SetUnixFileMode(path.Path, changed);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                problems.Add((path, e.Message));
            }
        }
    }

    /// <summary>As <c>ls</c> writes it, with the number for <c>chmod</c>: <c>rwxr-xr-x (755)</c>.</summary>
    public static string Text(UnixFileMode mode)
    {
        Span<char> text = stackalloc char[9];
        for (var i = 0; i < 9; i++) text[i] = ((int)mode & (1 << (8 - i))) != 0 ? "rwx"[i % 3] : '-';
        return $"{text} ({Convert.ToString((int)mode & 0b111_111_111, 8).PadLeft(3, '0')})";
    }
}
