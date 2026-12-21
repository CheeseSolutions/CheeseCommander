using CheeseCommander.Core.Files;

namespace CheeseCommander.Core.Programs;

/// <summary>Which files Enter runs itself, instead of handing them to the desktop, which may refuse to start programs.</summary>
public static class Programs
{
    /// <summary>Programs with an extension. Others of their kind, such as libraries and packages, are not for running.</summary>
    private static readonly HashSet<string> Runnable = new(["sh", "bash", "zsh", "fish", "appimage", "run"], StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// On Linux and macOS, a file the user may run. Not one whose name says it is a document: on disks from Windows every
    /// file can be run.
    /// </summary>
    public static bool Runs(EntryPath path, FileEntry entry)
    {
        if (OperatingSystem.IsWindows() || path.Container is not null || entry.IsFolder || entry.IsBroken) return false;
        if (FileKinds.Of(entry) != FileKind.Other && !Runnable.Contains(entry.Extension)) return false;
        try
        {
            return (File.GetUnixFileMode(path.Path) & UnixFileMode.UserExecute) != 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
