using CheeseCommander.Core.Files;
using CheeseCommander.Core.Listing;

namespace CheeseCommander.Core.Tests.Files;

public sealed class FolderSizeTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("cheesecommander-tests-").FullName;

    public FolderSizeTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "a", "deep"));
        Directory.CreateDirectory(Path.Combine(_root, "b"));
        File.WriteAllBytes(Path.Combine(_root, "a", "one"), new byte[1000]);
        File.WriteAllBytes(Path.Combine(_root, "a", "deep", ".two"), new byte[234]);
    }

    [Fact]
    public async Task Adds_up_everything_below_but_not_behind_links()
    {
        if (!OperatingSystem.IsWindows()) Directory.CreateSymbolicLink(Path.Combine(_root, "a", "loop"), _root);
        Assert.Equal(1234, await FolderSize.MeasureAsync(new LocalFileSystem(), EntryPath.Local(_root), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Sizes_stay_on_a_refresh_and_sort_the_folders()
    {
        using var browser = new FolderBrowser(new LocalFileSystem(), _ => { });
        await browser.OpenAsync(EntryPath.Local(_root), "a");
        browser.View.SetOrder(new EntryOrder(SortColumn.Size));
        await browser.MeasureAsync(browser.View.Rows);
        Assert.Equal(["..", "b", "a"], browser.View.Rows.Select(r => r.Name));
        await browser.RefreshAsync();
        Assert.Equal([null, 0, 1234], browser.View.Rows.Select(r => r.Size));
        Assert.Equal("a", browser.View.Current!.Name);
    }

    [Fact]
    public async Task Going_elsewhere_stops_it()
    {
        using var browser = new FolderBrowser(new LocalFileSystem(), _ => { });
        await browser.OpenAsync(EntryPath.Local(_root));
        var measuring = browser.MeasureAsync(browser.View.Rows);
        await browser.OpenAsync(EntryPath.Local(Path.Combine(_root, "a")));
        await measuring;
        Assert.All(browser.View.Rows, r => Assert.False(browser.View.IsMeasuring(r)));
        Assert.Null(browser.View.Rows.Single(r => r.Name == "deep").Size);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
