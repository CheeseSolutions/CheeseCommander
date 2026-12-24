using CheeseCommander.Core.Files;
using CheeseCommander.Core.Native;
using Microsoft.Win32.SafeHandles;

namespace CheeseCommander.Core.Operations;

/// <summary>
/// Copies one file. It is written under a temporary name and takes its real name when it is complete: a cancelled or
/// failed copy leaves nothing behind, and a file that is overwritten stays whole until then.
/// </summary>
internal static class FileCopier
{
    /// <summary>Up to this size the runtime copies in one go; above it there is progress, and a chance to stop.</summary>
    internal const long LargeFile = 4 * 1024 * 1024;

    private const int ChunkSize = 1024 * 1024;

    /// <param name="progress">Called with the bytes copied since the last call; what it throws stops the copy.</param>
    /// <param name="clone">False copies the data even where the disk can share it (tests).</param>
    public static void Copy(string source, string target, bool isLink, bool replace, RenameEntry rename, Action<long> progress, bool clone = true)
    {
        Write(target, replace, rename, temporary =>
        {
            if (isLink)
            {
                CopyLink(source, temporary);
            }
            else
            {
                CopyData(source, temporary, progress, clone);
            }
        });
    }

    /// <summary>Writes a file from an archive.</summary>
    /// <exception cref="IOException">Also when the content is not as long as the archive says.</exception>
    public static void Unpack(Stream content, FileEntry entry, string target, bool replace, RenameEntry rename, Action<long> progress) =>
        Write(target, replace, rename, temporary =>
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, BufferSize = 0 };
            // What the user's own settings (umask) forbid stays forbidden.
            if (!OperatingSystem.IsWindows() && entry.Mode is { } mode) options.UnixCreateMode = mode | UnixFileMode.UserRead | UnixFileMode.UserWrite;
            var size = 0L;
            using (var to = new FileStream(temporary, options))
            {
                var buffer = GC.AllocateUninitializedArray<byte>((int)Math.Clamp(entry.Size ?? 0, 1, ChunkSize));
                while (content.Read(buffer) is var count and > 0)
                {
                    to.Write(buffer, 0, count);
                    size += count;
                    progress(count);
                }
            }
            if (size != entry.Size) throw new IOException("The archive is damaged: the file is not as long as it should be.");
            SetModified(temporary, entry);
        });

    /// <summary>Makes a link from an archive, whether or not there is something where it leads.</summary>
    public static void UnpackLink(FileEntry entry, string target, bool replace, RenameEntry rename)
    {
        if (entry.LinkTarget is not { Length: > 0 } to) throw new IOException("The link cannot be read.");
        Write(target, replace, rename, temporary =>
        {
            if (entry.IsFolder)
            {
                Directory.CreateSymbolicLink(temporary, to);
            }
            else
            {
                File.CreateSymbolicLink(temporary, to);
            }
        });
    }

    public static void UnpackFolder(FileEntry entry, string target)
    {
        if (!OperatingSystem.IsWindows() && entry.Mode is { } mode)
        {
            // A read-only one could not be filled.
            Directory.CreateDirectory(target, mode | UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        else
        {
            Directory.CreateDirectory(target);
        }
    }

    public static void SetModified(string path, FileEntry entry)
    {
        try
        {
            if (entry.IsFolder)
            {
                Directory.SetLastWriteTimeUtc(path, entry.Modified.UtcDateTime);
            }
            else
            {
                File.SetLastWriteTimeUtc(path, entry.Modified.UtcDateTime);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // As in CopyFolderFacts; archives can also have dates that no disk can keep.
        }
    }

    /// <summary>Makes a file in one step, as others see it.</summary>
    /// <param name="write">Gets the temporary name to write to.</param>
    public static void Write(string target, bool replace, RenameEntry rename, Action<string> write)
    {
        var temporary = Path.Join(Path.GetDirectoryName(target), $".{Guid.NewGuid():N}.cheesecommander-part");
        try
        {
            write(temporary);
            if (!rename(temporary, target, replace)) throw new IOException("The copy could not be given its name.");
        }
        catch
        {
            TryDelete(temporary);
            throw;
        }
    }

    public static void CreateFolder(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(path);
        }
        else
        {
            // Closed to others until CopyFolderFacts: the source may be private.
            Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    /// <summary>The date, and the permissions or attributes, as far as the target's disk can keep them.</summary>
    public static void CopyFolderFacts(string source, string target)
    {
        try
        {
            var modified = Directory.GetLastWriteTimeUtc(source);
            if (OperatingSystem.IsWindows())
            {
                Directory.SetLastWriteTimeUtc(target, modified);
                const FileAttributes Kept = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReadOnly;
                File.SetAttributes(target, File.GetAttributes(target) | (File.GetAttributes(source) & Kept));
            }
            else
            {
                Directory.SetLastWriteTimeUtc(target, modified);
                File.SetUnixFileMode(target, File.GetUnixFileMode(source));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // FAT and some network disks refuse; the content is what matters.
        }
    }

    private static void CopyLink(string source, string target)
    {
        var info = new FileInfo(source);
        var to = info.LinkTarget ?? throw new IOException("The link cannot be read.");
        // Only Windows tells links to folders and links to files apart.
        if (info.Attributes.HasFlag(FileAttributes.Directory))
        {
            Directory.CreateSymbolicLink(target, to);
        }
        else
        {
            File.CreateSymbolicLink(target, to);
        }
    }

    private static void CopyData(string source, string target, Action<long> progress, bool clone)
    {
        var size = new FileInfo(source).Length;
        // Pipes and devices report no size, and reading one can block forever.
        if (size == 0 && !OperatingSystem.IsWindows() && !Unix.IsRegularFile(source))
        {
            throw new IOException("It is not a regular file (a pipe, socket or device) and cannot be copied.");
        }

        if (size <= LargeFile)
        {
            File.Copy(source, target);
            progress(size);
        }
        else if (OperatingSystem.IsWindows())
        {
            Windows.Copy(source, target, progress);
        }
        else if (clone && OperatingSystem.IsMacOS() && Unix.CloneOnMac(source, target))
        {
            progress(size);
        }
        else
        {
            CopyInChunks(source, target, progress, clone);
        }
    }

    private static void CopyInChunks(string source, string target, Action<long> progress, bool clone)
    {
        using var from = File.OpenHandle(source, options: FileOptions.SequentialScan);
        using (var to = OpenNew(target))
        {
            if (clone && OperatingSystem.IsLinux() && Unix.CloneOnLinux(from, to))
            {
                progress(RandomAccess.GetLength(from));
            }
            else
            {
                var buffer = GC.AllocateUninitializedArray<byte>(ChunkSize);
                long offset = 0;
                while (RandomAccess.Read(from, buffer, offset) is var count and > 0)
                {
                    RandomAccess.Write(to, buffer.AsSpan(0, count), offset);
                    offset += count;
                    progress(count);
                }
            }
        }

        try
        {
            File.SetLastWriteTimeUtc(target, File.GetLastWriteTimeUtc(source));
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(target, File.GetUnixFileMode(source));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // As in CopyFolderFacts.
        }
    }

    private static SafeFileHandle OpenNew(string path)
    {
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, BufferSize = 0 };
        if (OperatingSystem.IsWindows()) return File.OpenHandle(path, FileMode.CreateNew, FileAccess.Write);
        options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        // The stream only creates the file with its mode; File.OpenHandle cannot set one.
        using (new FileStream(path, options))
        {
        }
        return File.OpenHandle(path, FileMode.Open, FileAccess.Write);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The first error is the one to report.
        }
    }
}
