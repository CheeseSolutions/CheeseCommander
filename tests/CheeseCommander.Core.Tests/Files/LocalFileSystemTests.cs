using CheeseCommander.Core.Files;

namespace CheeseCommander.Core.Tests.Files;

/// <summary>The real disk, in a temporary folder.</summary>
public sealed class LocalFileSystemTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("cheesecommander-tests-").FullName;
    private readonly LocalFileSystem _files = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private EntryPath Folder => EntryPath.Local(_root);

    [Fact]
    public async Task Lists_files_and_folders_with_their_facts()
    {
        File.WriteAllText(In("a.txt"), "hello");
        File.SetLastWriteTimeUtc(In("a.txt"), new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc));
        Directory.CreateDirectory(In("sub"));
        File.WriteAllText(Path.Combine(In("sub"), "not-listed"), "");

        var entries = (await _files.ListAsync(Folder, Cancellation)).ToDictionary(e => e.Name);

        Assert.Equal(["a.txt", "sub"], entries.Keys.Order());
        Assert.Equal(5, entries["a.txt"].Size);
        Assert.Equal(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero), entries["a.txt"].Modified);
        Assert.False(entries["a.txt"].IsFolder);
        Assert.True(entries["sub"].IsFolder);
        Assert.Null(entries["sub"].Size);
    }

    [Fact]
    public async Task Hidden_files_are_listed_and_marked()
    {
        File.WriteAllText(In(".hidden"), "");
        if (OperatingSystem.IsWindows()) File.SetAttributes(In(".hidden"), FileAttributes.Hidden);

        Assert.True(Assert.Single(await _files.ListAsync(Folder, Cancellation)).IsHidden);
    }

    [Fact]
    public async Task Links_show_their_target()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Creating links on Windows needs a privilege.");
        File.WriteAllText(In("a.txt"), "hello");
        Directory.CreateDirectory(In("sub"));
        File.CreateSymbolicLink(In("to-file"), "a.txt");
        Directory.CreateSymbolicLink(In("to-folder"), "sub");
        File.CreateSymbolicLink(In("broken"), "nowhere");
        File.CreateSymbolicLink(In("loop"), "loop");

        var entries = (await _files.ListAsync(Folder, Cancellation)).ToDictionary(e => e.Name);

        Assert.False(entries["a.txt"].IsLink);
        Assert.True(entries["to-file"] is { IsLink: true, IsBroken: false, IsFolder: false, Size: 5 });
        Assert.True(entries["to-folder"] is { IsLink: true, IsBroken: false, IsFolder: true, Size: null });
        Assert.True(entries["broken"] is { IsLink: true, IsBroken: true, IsFolder: false });
        Assert.True(entries["loop"] is { IsLink: true, IsBroken: true, IsFolder: false });
    }

    [Fact]
    public async Task A_missing_folder_is_an_error() =>
        await Assert.ThrowsAsync<DirectoryNotFoundException>(() => _files.ListAsync(Folder.Child("nope"), Cancellation));

    [Fact]
    public async Task Knows_the_free_space()
    {
        var space = await _files.SpaceAsync(Folder);
        Assert.NotNull(space);
        Assert.InRange(space.Free, 1, space.Total);
    }

    [Fact]
    public async Task Makes_a_folder_once()
    {
        await _files.CreateFolderAsync(Folder.Child("new"));
        Assert.True(Directory.Exists(In("new")));
        await Assert.ThrowsAsync<IOException>(() => _files.CreateFolderAsync(Folder.Child("new")));
    }

    [Fact]
    public async Task A_path_in_a_container_is_refused() =>
        await Assert.ThrowsAsync<ArgumentException>(() => _files.ListAsync(EntryPath.RootOf(Folder.Child("a.zip")), Cancellation));

    [Fact]
    public async Task Watching_reports_a_change()
    {
        using var changed = new SemaphoreSlim(0);
        using var watch = _files.Watch(Folder, () => changed.Release());
        Assert.NotNull(watch);

        File.WriteAllText(In("new.txt"), "");
        Assert.True(await changed.WaitAsync(TimeSpan.FromSeconds(20), Cancellation));
    }

    [Fact]
    public async Task Watching_merges_a_burst()
    {
        var calls = 0;
        using var watch = _files.Watch(Folder, () => Interlocked.Increment(ref calls));
        for (var i = 0; i < 500; i++) File.WriteAllText(In($"{i}.txt"), "x");
        await Task.Delay(TimeSpan.FromSeconds(1), Cancellation);

        Assert.InRange(calls, 1, 100);
    }

    [Fact]
    public void A_missing_folder_cannot_be_watched() => Assert.Null(_files.Watch(Folder.Child("nope"), () => { }));

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string In(string name) => Path.Combine(_root, name);
}
