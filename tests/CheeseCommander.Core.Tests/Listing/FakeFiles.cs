using CheeseCommander.Core.Files;

namespace CheeseCommander.Core.Tests.Listing;

/// <summary>Folders in memory: each a list of file names.</summary>
internal sealed class FakeFiles : IFileSystem
{
    public Dictionary<EntryPath, string[]> Folders { get; } = [];

    public Dictionary<EntryPath, Task> Delays { get; } = [];

    public Action? Changed { get; private set; }

    public int Watches { get; private set; }

    public async Task<IReadOnlyList<FileEntry>> ListAsync(EntryPath folder, CancellationToken cancellationToken = default)
    {
        if (Delays.TryGetValue(folder, out var delay)) await delay;
        return Folders.TryGetValue(folder, out var names)
            ? [.. names.Select(n => new FileEntry { Name = n })]
            : throw new DirectoryNotFoundException($"{folder} is gone.");
    }

    public Task<DiskSpace?> SpaceAsync(EntryPath folder) => Task.FromResult<DiskSpace?>(null);

    public IDisposable? Watch(EntryPath folder, Action changed)
    {
        Changed = changed;
        Watches++;
        return new Watcher(() => Watches--);
    }

    public Task<Stream> OpenReadAsync(EntryPath file) => throw new NotSupportedException();

    public Task CreateFolderAsync(EntryPath folder) => throw new NotSupportedException();
}

file sealed class Watcher(Action stop) : IDisposable
{
    public void Dispose() => stop();
}
