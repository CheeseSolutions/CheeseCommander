using System.Globalization;
using CheeseCommander.Core.Files;

namespace CheeseCommander.Core.Tests.Files;

public sealed class EntryOrderTests
{
    private static readonly FileEntry[] Entries =
    [
        new() { Name = "b10.txt", Size = 5, Modified = DateTimeOffset.UnixEpoch.AddDays(3) },
        new() { Name = "zoo", IsFolder = true, Modified = DateTimeOffset.UnixEpoch.AddDays(9) },
        new() { Name = "B2.txt", Size = 5, Modified = DateTimeOffset.UnixEpoch.AddDays(1) },
        new() { Name = "a.zip", Size = 90, Modified = DateTimeOffset.UnixEpoch.AddDays(2) },
        new() { Name = "art", IsFolder = true, Modified = DateTimeOffset.UnixEpoch.AddDays(8) },
    ];

    [Theory]
    [InlineData(SortColumn.Name, false, "art zoo a.zip B2.txt b10.txt")]
    [InlineData(SortColumn.Name, true, "zoo art b10.txt B2.txt a.zip")]
    [InlineData(SortColumn.Extension, false, "art zoo B2.txt b10.txt a.zip")]
    [InlineData(SortColumn.Size, true, "art zoo a.zip B2.txt b10.txt")]
    [InlineData(SortColumn.Modified, false, "art zoo B2.txt a.zip b10.txt")]
    public void Folders_first_then_the_column_then_the_name(SortColumn column, bool descending, string expected) =>
        Assert.Equal(expected, string.Join(' ', new EntryOrder(column, descending).Sort(Entries).Select(e => e.Name)));

    [Theory]
    [InlineData("file2", "file10")]
    [InlineData("a", "B")]
    [InlineData("a", "a1")]
    [InlineData("v1.9", "v1.10")]
    [InlineData("99999999999999999999998", "99999999999999999999999")]
    [InlineData("a01", "a1")]
    public void Names_compare_naturally(string first, string second)
    {
        Assert.Equal([first, second], Sort(first, second));
        Assert.Equal([first, second], Sort(second, first));
    }

    [Theory]
    [InlineData("en-US", "alma árvíz csak cukor élet zene")]
    [InlineData("hu-HU", "alma árvíz cukor csak élet zene")]
    public void Names_follow_the_users_language(string language, string expected)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(language);
        try
        {
            Assert.Equal(expected.Split(' '), Sort("zene", "élet", "csak", "árvíz", "cukor", "alma"));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Theory]
    [InlineData("a.tar.gz", false, "gz")]
    [InlineData(".bashrc", false, "")]
    [InlineData("README", false, "")]
    [InlineData("conf.d", true, "")]
    public void The_extension(string name, bool isFolder, string expected) =>
        Assert.Equal(expected, new FileEntry { Name = name, IsFolder = isFolder }.Extension);

    private static IEnumerable<string> Sort(params string[] names) =>
        new EntryOrder().Sort(names.Select(n => new FileEntry { Name = n })).Select(e => e.Name);
}
