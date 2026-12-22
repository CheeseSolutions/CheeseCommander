using System.IO.Enumeration;
using CheeseCommander.Core.Native;

namespace CheeseCommander.Core.Files;

/// <summary>The disks of this computer, and whatever the OS mounts.</summary>
public sealed class LocalFileSystem : IFileSystem
{
    private static readonly EnumerationOptions Everything = new()
    {
        AttributesToSkip = 0,
        IgnoreInaccessible = false,
        ReturnSpecialDirectories = false,
    };

    public Task<IReadOnlyList<FileEntry>> ListAsync(EntryPath folder, CancellationToken cancellationToken = default)
    {
        var path = LocalPath(folder);
        return Task.Run<IReadOnlyList<FileEntry>>(
            () =>
            {
                var entries = new List<FileEntry>();
                foreach (var entry in new FileSystemEnumerable<FileEntry>(path, Read, Everything))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    entries.Add(entry);
                }
                return entries;
            },
            cancellationToken);
    }

    public Task CreateFolderAsync(EntryPath folder)
    {
        var path = LocalPath(folder);
        return Task.Run(() =>
        {
            // .NET takes an existing folder for a success.
            if (Path.Exists(path)) throw new IOException($"'{folder.Name}' already exists.");
            Directory.CreateDirectory(path);
        });
    }

    public Task<Stream> OpenReadAsync(EntryPath file)
    {
        var path = LocalPath(file);
        return Task.Run<Stream>(() =>
        {
            // Opening a pipe waits for its other end.
            if (!OperatingSystem.IsWindows() && File.Exists(path) && !Unix.IsRegularFile(path)) throw new IOException($"'{file.Name}' is not a regular file.");
            // Others may go on writing to it, or delete it.
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 0, useAsync: false);
        });
    }

    public Task<DiskSpace?> SpaceAsync(EntryPath folder)
    {
        var path = LocalPath(folder);
        return Task.Run(() =>
        {
            try
            {
                var drive = new DriveInfo(path is "/" or "/run/host/root" ? Flatpak.SystemDisk : path);
                return new DiskSpace(drive.AvailableFreeSpace, drive.TotalSize);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
            {
                // Windows: a network folder has no drive letter.
                return null;
            }
        });
    }

    public IDisposable? Watch(EntryPath folder, Action changed) => FolderWatcher.TryStart(LocalPath(folder), changed);

    private static string LocalPath(EntryPath path) =>
        path.Container is null ? path.Path : throw new ArgumentException($"'{path}' is not on the local disk.", nameof(path));

    private static FileEntry Read(ref FileSystemEntry entry)
    {
        if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint) && ReadLink(ref entry) is { } link) return link;
        return new FileEntry
        {
            Name = entry.FileName.ToString(),
            IsFolder = entry.IsDirectory,
            IsHidden = entry.IsHidden,
            Size = entry.IsDirectory ? null : entry.Length,
            Modified = entry.LastWriteTimeUtc,
        };
    }

    /// <summary>Null when it is no link: Windows also marks cloud files and deduplicated ones as reparse points.</summary>
    private static FileEntry? ReadLink(ref FileSystemEntry entry)
    {
        var path = entry.ToFullPath();
        FileSystemInfo self = entry.IsDirectory ? new DirectoryInfo(path) : new FileInfo(path);
        FileSystemInfo? target = null;
        try
        {
            if (self.LinkTarget is null) return null;
            target = self.ResolveLinkTarget(returnFinalTarget: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A loop, or a target the user may not see: shown as broken.
        }

        var found = target is { Exists: true };
        var isFolder = found && target is DirectoryInfo;
        return new FileEntry
        {
            Name = entry.FileName.ToString(),
            IsFolder = isFolder,
            IsLink = true,
            IsBroken = !found,
            IsHidden = entry.IsHidden,
            Size = isFolder ? null : found ? ((FileInfo)target!).Length : 0,
            Modified = found ? target!.LastWriteTimeUtc : entry.LastWriteTimeUtc,
        };
    }
}
