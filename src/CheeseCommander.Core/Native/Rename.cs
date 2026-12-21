using System.Runtime.InteropServices;

namespace CheeseCommander.Core.Native;

/// <summary>Renames a file, link or folder, also into another folder.</summary>
/// <returns>False when the target is on another disk: it has to be copied.</returns>
internal delegate bool RenameEntry(string source, string target, bool replace);

/// <summary>
/// The OS's own rename. <see cref="File.Move(string, string)"/> quietly copies to another disk, without progress or a
/// way to stop.
/// </summary>
internal static partial class Rename
{
    private const int NotSameDevice = 17;
    private const int CrossDevice = 18;
    private const int NotPermitted = 1;
    private const int AccessDenied = 13;

    public static bool TryRename(string source, string target, bool replace)
    {
        if (OperatingSystem.IsWindows()) return Windows.TryRename(source, target, replace);

        // rename() replaces files without asking.
        if (!replace && Exists(target)) throw new IOException($"'{target}' already exists.");
        if (UnixRename(source, target) == 0) return true;
        var error = Marshal.GetLastPInvokeError();
        return error switch
        {
            CrossDevice => false,
            NotPermitted or AccessDenied => throw new UnauthorizedAccessException(Marshal.GetPInvokeErrorMessage(error)),
            _ => throw new IOException(Marshal.GetPInvokeErrorMessage(error)),
        };
    }

    internal static bool IsOtherDisk(int windowsError) => windowsError == NotSameDevice;

    private static bool Exists(string path)
    {
        try
        {
            File.GetAttributes(path);
            return true;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
    }

    [LibraryImport("libc", EntryPoint = "rename", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int UnixRename(string source, string target);
}
