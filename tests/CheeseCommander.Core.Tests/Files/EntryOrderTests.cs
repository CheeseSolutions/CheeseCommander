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
        Assert.Equal(expected, string.Join(' ', Entries.Order(new EntryOrder(column, descending)).Select(e => e.Name)));

    [Theory]
    [InlineData("file2", "file10")]
    [InlineData("a", "B")]
    [InlineData("a", "a1")]
    [InlineData("v1.9", "v1.10")]
    [InlineData("99999999999999999999998", "99999999999999999999999")]
    [InlineData("a01", "a1")]
    public void Names_compare_naturally(string first, string second)
    {
        Assert.True(NaturalComparer.Instance.Compare(first, second) < 0);
        Assert.True(NaturalComparer.Instance.Compare(second, first) > 0);
        Assert.Equal(0, NaturalComparer.Instance.Compare(first, first));
    }

    [Theory]
    [InlineData("a.tar.gz", false, "gz")]
    [InlineData(".bashrc", false, "")]
    [InlineData("README", false, "")]
    [InlineData("conf.d", true, "")]
    public void The_extension(string name, bool isFolder, string expected) =>
        Assert.Equal(expected, new FileEntry { Name = name, IsFolder = isFolder }.Extension);
}
