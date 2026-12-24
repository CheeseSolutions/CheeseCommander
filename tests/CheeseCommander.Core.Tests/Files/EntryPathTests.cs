using CheeseCommander.Core.Files;

namespace CheeseCommander.Core.Tests.Files;

public sealed class EntryPathTests
{
    private static readonly string Root = Path.GetPathRoot(Path.GetTempPath())!;

    [Fact]
    public void A_local_path_goes_down_and_up_to_the_root()
    {
        var root = EntryPath.Local(Root);
        var file = root.Child("docs").Child("a.txt");

        Assert.Equal(Path.Combine(Root, "docs", "a.txt"), file.Path);
        Assert.Equal("a.txt", file.Name);
        Assert.Equal(root, file.Parent!.Parent);
        Assert.Null(root.Parent);
        Assert.Equal(Root, root.Name);
    }

    [Fact]
    public void A_trailing_separator_makes_no_difference() =>
        Assert.Equal(EntryPath.Local(Path.Combine(Root, "docs")), EntryPath.Local(Path.Combine(Root, "docs") + Path.DirectorySeparatorChar));

    [Fact]
    public void Leaving_a_container_leads_to_the_folder_that_holds_it()
    {
        var archive = EntryPath.Local(Path.Combine(Root, "docs", "a.zip"));
        var inside = EntryPath.RootOf(archive);
        var file = inside.Child("src").Child("b.txt");

        Assert.Equal("/src/b.txt", file.Path);
        Assert.Equal("b.txt", file.Name);
        Assert.Equal(inside, file.Parent!.Parent);
        Assert.Equal(archive.Parent, inside.Parent);
        Assert.NotEqual(archive, inside);
        Assert.Equal("a.zip", inside.Name);
        Assert.Equal(archive.Parent, file.OnDisk);
        Assert.Equal(archive.Parent, EntryPath.RootOf(file).OnDisk);
    }

    [Fact]
    public void Containers_nest()
    {
        var outer = EntryPath.RootOf(EntryPath.Local(Path.Combine(Root, "a.zip")));
        var inner = EntryPath.RootOf(outer.Child("b.zip"));

        Assert.Equal(outer, inner.Parent);
        Assert.Equal(inner.Child("c"), EntryPath.RootOf(outer.Child("b.zip")).Child("c"));
    }

    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("../evil")]
    [InlineData("/etc")]
    public void A_name_cannot_leave_the_folder(string name)
    {
        var local = EntryPath.Local(Path.Combine(Root, "docs"));
        Assert.Throws<ArgumentException>(() => local.Child(name));
        Assert.Throws<ArgumentException>(() => EntryPath.RootOf(local).Child(name));
    }

    [Fact]
    public void Case_matters_where_the_disk_says_so() =>
        Assert.Equal(!OperatingSystem.IsLinux(), EntryPath.Local(Path.Combine(Root, "Docs")).Equals(EntryPath.Local(Path.Combine(Root, "docs"))));
}
