using CheeseCommander.Core.Files;

namespace CheeseCommander.Core.Archives;

/// <summary>
/// Adds the insides of archives to the local disk, to look at and copy from. An archive stays open as long as someone
/// watches a folder in it or keeps it open; without that, each call opens it again.
/// </summary>
/// <param name="local">Everything that is not in an archive.</param>
/// <param name="temporary">The folder for unpacked data. What is put there is gone when the app ends.</param>
public sealed class ArchiveFileSystem(IFileSystem local, string temporary) : IFileSystem
{
    /// <summary>Up to this size a file that is read back and forth is unpacked to memory.</summary>
    private const long LargestInMemory = 16 * 1024 * 1024;

    private readonly Lock _lock = new();
    private readonly Dictionary<EntryPath, OpenArchive> _open = [];

    public Task<IReadOnlyList<FileEntry>> ListAsync(EntryPath folder, CancellationToken cancellationToken = default)
    {
        if (folder.Container is not { } container) return local.ListAsync(folder, cancellationToken);
        return Task.Run<IReadOnlyList<FileEntry>>(
            async () =>
            {
                using var open = Take(container);
                var archive = await open.Archive.UseAsync(cancellationToken);
                try
                {
                    var node = archive.Root.Find(folder.Path);
                    if (node is null) throw new DirectoryNotFoundException($"'{folder.Name}' is not in the archive any more.");
                    if (node.Children is null) throw new IOException($"'{folder.Name}' is not a folder.");
                    return [.. node.Children.Values.Select(n => n.Describe())];
                }
                finally
                {
                    archive.Release();
                }
            },
            cancellationToken);
    }

    public Task CreateFolderAsync(EntryPath folder) =>
        folder.Container is null ? local.CreateFolderAsync(folder) : throw new IOException("Archives cannot be changed yet.");

    public async Task<Stream> OpenReadAsync(EntryPath file)
    {
        if (file.Container is null) return await local.OpenReadAsync(file);
        var content = await OpenOnceAsync(file);
        if (content.CanSeek) return content;
        return await Task.Run<Stream>(() =>
        {
            using (content)
            {
                if (content.Length <= LargestInMemory)
                {
                    var memory = new MemoryStream();
                    content.CopyTo(memory);
                    memory.Position = 0;
                    return memory;
                }
                var unpacked = TemporaryFile.Fill(temporary, content, CancellationToken.None);
                return new ContentStream(new SliceStream(unpacked, 0, RandomAccess.GetLength(unpacked)), RandomAccess.GetLength(unpacked), unpacked.Dispose);
            }
        });
    }

    public Task<Stream> OpenOnceAsync(EntryPath file)
    {
        if (file.Container is not { } container) return local.OpenOnceAsync(file);
        return Task.Run<Stream>(async () =>
        {
            using var open = Take(container);
            var archive = await open.Archive.UseAsync(CancellationToken.None);
            try
            {
                var node = archive.Root.Find(file.Path) ?? throw new FileNotFoundException($"'{file.Name}' is not in the archive any more.");
                if (node.Content is not { } content) throw new IOException(node.Problem ?? $"'{file.Name}' is not a file.");
                var size = node.Entry.Size ?? 0;
                return new ContentStream(archive.OpenContent(content, size), size, archive.Release);
            }
            catch
            {
                archive.Release();
                throw;
            }
        });
    }

    public Task<DiskSpace?> SpaceAsync(EntryPath folder) =>
        folder.Container is null ? local.SpaceAsync(folder) : Task.FromResult<DiskSpace?>(null);

    /// <summary>A folder in an archive changes when the archive's file does.</summary>
    public IDisposable? Watch(EntryPath folder, Action changed)
    {
        if (folder.Container is not { } container) return local.Watch(folder, changed);
        var file = FileOnDisk(container);
        var stamp = Stamp.Of(file);
        var hold = Take(container);
        var watch = local.Watch(file.Parent!, () =>
        {
            // Mostly it is another file in the same folder.
            var now = Stamp.Of(file);
            if (Interlocked.Exchange(ref stamp, now) != now) changed();
        });
        return new Closing(() =>
        {
            watch?.Dispose();
            hold.Dispose();
        });
    }

    public IDisposable? KeepOpen(EntryPath path) => path.Container is { } container ? Take(container) : local.KeepOpen(path);

    private static EntryPath FileOnDisk(EntryPath path)
    {
        while (path.Container is { } container) path = container;
        return path;
    }

    private Hold Take(EntryPath container)
    {
        lock (_lock)
        {
            if (!_open.TryGetValue(container, out var archive))
            {
                archive = new OpenArchive(FileOnDisk(container), cancellationToken => OpenAsync(container, cancellationToken));
                _open.Add(container, archive);
            }
            archive.Users++;
            return new Hold(this, container, archive);
        }
    }

    private async Task<Archive> OpenAsync(EntryPath container, CancellationToken cancellationToken)
    {
        var kind = ArchiveKinds.Of(container.Name) ?? throw new IOException($"'{container.Name}' is not an archive that can be opened.");
        if (container.Container is null)
        {
            // Others may go on writing to it, or delete it.
            var file = File.OpenHandle(container.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return Archive.Open(kind, file, temporary, cancellationToken);
        }
        await using var packed = await OpenOnceAsync(container);
        return Archive.Open(kind, TemporaryFile.Fill(temporary, packed, cancellationToken), temporary, cancellationToken);
    }

    /// <summary>One user's claim on an archive.</summary>
    private sealed class Hold(ArchiveFileSystem owner, EntryPath container, OpenArchive archive) : IDisposable
    {
        private bool _disposed;

        public OpenArchive Archive { get; } = archive;

        public void Dispose()
        {
            lock (owner._lock)
            {
                if (_disposed) return;
                _disposed = true;
                if (--Archive.Users > 0) return;
                owner._open.Remove(container);
            }
            Archive.Close();
        }
    }

    private sealed class Closing(Action close) : IDisposable
    {
        public void Dispose() => close();
    }
}
