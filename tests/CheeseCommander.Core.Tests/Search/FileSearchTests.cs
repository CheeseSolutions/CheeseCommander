using System.Text;
using CheeseCommander.Core.Files;
using CheeseCommander.Core.Search;

namespace CheeseCommander.Core.Tests.Search;

public sealed class FileSearchTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("cheesecommander-tests-").FullName;

    public FileSearchTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "sub", "deep"));
        Directory.CreateDirectory(Path.Combine(_root, ".git"));
        File.WriteAllText(Path.Combine(_root, "Report 1.txt"), "Nothing here");
        File.WriteAllText(Path.Combine(_root, "sub", "photo.jpg"), "\0\u0001árvíztűrő\0");
        File.WriteAllText(Path.Combine(_root, "sub", "deep", "report.md"), "ÁRVÍZTŰRŐ", Encoding.Unicode);
        File.WriteAllText(Path.Combine(_root, "sub", "deep", "empty"), "");
        File.WriteAllText(Path.Combine(_root, ".git", "report"), "");
        if (OperatingSystem.IsWindows()) File.SetAttributes(Path.Combine(_root, ".git"), FileAttributes.Hidden | FileAttributes.Directory);
    }

    [Theory]
    [InlineData("report", "", false, "Report 1.txt|report.md")]
    [InlineData("*.jpg; *.md", "", false, "photo.jpg|report.md")]
    [InlineData("deep", "", false, "deep")]
    [InlineData("", "árvíztűrő", false, "photo.jpg|report.md")]
    [InlineData("", "árvíztűrő", true, "photo.jpg")]
    [InlineData("*.md", "nothing", false, "")]
    public async Task Finds_by_name_and_text(string names, string text, bool matchCase, string expected)
    {
        var found = await RunAsync(new SearchQuery(EntryPath.Local(_root), names, text, matchCase));
        Assert.Equal(expected, string.Join('|', found.Select(h => h.Entry.Name).Order(StringComparer.OrdinalIgnoreCase)));
        Assert.All(found, h => Assert.True(Path.Exists(h.Path.Path)));
    }

    [Fact]
    public async Task Hidden_folders_are_searched_only_on_request()
    {
        Assert.Equal(2, (await RunAsync(new SearchQuery(EntryPath.Local(_root), "report"))).Count);
        Assert.Equal(3, (await RunAsync(new SearchQuery(EntryPath.Local(_root), "report", IncludeHidden: true))).Count);
    }

    [Fact]
    public async Task Links_that_lead_back_and_pipes_do_not_stop_it()
    {
        if (OperatingSystem.IsWindows()) return;
        Directory.CreateSymbolicLink(Path.Combine(_root, "sub", "loop"), _root);
        using (var process = System.Diagnostics.Process.Start("mkfifo", [Path.Combine(_root, "pipe")])) await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, (await RunAsync(new SearchQuery(EntryPath.Local(_root), "", "árvíz"))).Count);
        await Assert.ThrowsAsync<IOException>(() => new LocalFileSystem().OpenReadAsync(EntryPath.Local(Path.Combine(_root, "pipe"))));
    }

    [Theory]
    [InlineData("needle", true)]
    [InlineData("n", true)]
    [InlineData("xneedley", true)]
    [InlineData("needles", false)]
    public async Task Text_across_two_chunks_is_found(string text, bool expected)
    {
        for (var before = 1; before < 12; before++)
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(new string('x', before) + "needleyyyyyyyyyyyyyyyyy"));
            Assert.Equal(expected, await TextFinder.ContainsAsync(stream, text, matchCase: true, TestContext.Current.CancellationToken, chunkSize: 4));
        }
    }

    [Fact]
    public async Task It_can_be_cancelled()
    {
        using var cancel = new CancellationTokenSource();
        var search = new FileSearch(new LocalFileSystem(), new SearchQuery(EntryPath.Local(_root), ""));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => search.RunAsync(_ => cancel.Cancel(), cancel.Token));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static async Task<List<SearchHit>> RunAsync(SearchQuery query)
    {
        var found = new List<SearchHit>();
        await new FileSearch(new LocalFileSystem(), query).RunAsync(found.Add, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        return found;
    }
}
