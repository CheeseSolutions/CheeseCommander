using CheeseCommander.Core.Files;
using CheeseCommander.Core.Listing;

namespace CheeseCommander.Core.Tests.Listing;

public sealed class FolderBrowserTests : IDisposable
{
    private static readonly EntryPath Home = EntryPath.Local(Path.Join(Path.GetTempPath(), "home"));

    private readonly FakeFiles _files = new();
    private readonly FolderBrowser _browser;

    public FolderBrowserTests()
    {
        _browser = new FolderBrowser(_files, action => action());
        _files.Folders[Home.Parent!] = ["home", "other"];
        _files.Folders[Home] = ["docs", "music"];
        _files.Folders[Home.Child("music")] = ["a.mp3"];
    }

    [Fact]
    public async Task Going_up_puts_the_cursor_on_the_folder_it_came_from()
    {
        Assert.True(await _browser.OpenAsync(Home.Child("music")));
        Assert.True(await _browser.UpAsync());
        Assert.Equal(Home, _browser.Folder);
        Assert.Equal("music", _browser.View.Current!.Name);
    }

    [Fact]
    public async Task A_folder_that_cannot_be_opened_changes_nothing_but_the_problem()
    {
        await _browser.OpenAsync(Home);
        Assert.False(await _browser.OpenAsync(Home.Child("nope")));
        Assert.Equal(Home, _browser.Folder);
        Assert.NotNull(_browser.Problem);
        Assert.Equal(1, _files.Watches);

        await _browser.OpenAsync(Home.Child("music"));
        Assert.Null(_browser.Problem);
    }

    [Fact]
    public async Task The_last_request_wins()
    {
        var slow = new TaskCompletionSource();
        _files.Delays[Home] = slow.Task;
        var first = _browser.OpenAsync(Home);
        Assert.True(await _browser.OpenAsync(Home.Child("music")));
        slow.SetResult();

        Assert.False(await first);
        Assert.Equal(Home.Child("music"), _browser.Folder);
        Assert.Equal(1, _files.Watches);
    }

    [Fact]
    public async Task Changes_show_up_and_a_deleted_folder_leads_to_one_that_exists()
    {
        await _browser.OpenAsync(Home.Child("music"));
        _files.Folders[Home.Child("music")] = ["a.mp3", "b.mp3"];
        _files.Changed!();
        Assert.Equal(3, _browser.View.Rows.Count);

        _files.Folders.Remove(Home.Child("music"));
        _files.Folders.Remove(Home);
        await _browser.RefreshAsync();
        Assert.Equal(Home.Parent, _browser.Folder);
    }

    public void Dispose()
    {
        _browser.Dispose();
        Assert.Equal(0, _files.Watches);
    }

    private sealed class FakeFiles : IFileSystem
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

        public IDisposable? Watch(EntryPath folder, Action changed)
        {
            Changed = changed;
            Watches++;
            return new Watcher(() => Watches--);
        }

        public Task CreateFolderAsync(EntryPath folder) => throw new NotSupportedException();
    }

    private sealed class Watcher(Action stop) : IDisposable
    {
        public void Dispose() => stop();
    }
}
