using CheeseCommander.Core.Files;
using CheeseCommander.Core.Listing;

namespace CheeseCommander.Core.Tests.Listing;

public sealed class FolderViewTests
{
    private readonly FolderView _view = new();

    public FolderViewTests() => _view.Show([Folder("dir"), File("b.txt"), File("a.jpg"), File(".x") with { IsHidden = true }], hasUp: true);

    private string Rows => string.Join(' ', _view.Rows.Select(r => r.Name));

    private string Targets => string.Join(' ', _view.Targets.Select(r => r.Name));

    [Fact]
    public void Shows_the_way_up_first_and_hides_hidden_files()
    {
        Assert.Equal(".. dir a.jpg b.txt", Rows);
        Assert.Equal(0, _view.Cursor);
        _view.SortBy(SortColumn.Name);
        Assert.Equal(".. dir b.txt a.jpg", Rows);
        _view.SetShowHidden(true);
        Assert.Equal(".. dir b.txt a.jpg .x", Rows);
    }

    [Fact]
    public void Commands_work_on_the_marks_or_else_the_cursor()
    {
        Assert.Equal("", Targets);
        _view.MoveTo(2);
        Assert.Equal("a.jpg", Targets);
        _view.ToggleMark(3);
        Assert.Equal("b.txt", Targets);
        _view.ToggleMark(0);
        Assert.Equal(1, _view.MarkedCount);
    }

    [Fact]
    public void A_refresh_keeps_the_cursor_and_the_marks()
    {
        _view.MoveTo(3);
        _view.ToggleMark(2);
        _view.ToggleMark(3);
        _view.Refresh([File("0"), File("b.txt")]);
        Assert.Equal("b.txt", _view.Current!.Name);
        Assert.Equal("b.txt", Targets);

        _view.Refresh([File("0")]);
        Assert.Equal("0", _view.Current!.Name);
        Assert.Equal(0, _view.MarkedCount);
    }

    [Fact]
    public void What_the_filter_hides_is_not_marked()
    {
        _view.MarkAll();
        _view.SetFilter("A.J");
        Assert.Equal(".. a.jpg", Rows);
        Assert.Equal("a.jpg", Targets);
        _view.SetFilter("");
        Assert.Equal("a.jpg", Targets);
    }

    [Fact]
    public void Masks_and_inverting_touch_only_files()
    {
        _view.MarkFiles("*.JPG; *.png", mark: true);
        Assert.Equal("a.jpg", Targets);
        _view.InvertFiles();
        Assert.Equal("b.txt", Targets);
        _view.MarkFiles("*", mark: false);
        Assert.Equal(0, _view.MarkedCount);
    }

    [Fact]
    public void Jumps_from_the_cursor_and_around()
    {
        _view.MoveTo(3);
        Assert.True(_view.JumpTo("A"));
        Assert.Equal("a.jpg", _view.Current!.Name);
        Assert.False(_view.JumpTo("zzz"));
        Assert.False(_view.JumpTo("."));
    }

    [Fact]
    public void An_empty_disk_has_no_cursor()
    {
        _view.Show([], hasUp: false);
        _view.MoveTo(5);
        Assert.Equal(-1, _view.Cursor);
        Assert.Null(_view.Current);
        Assert.False(_view.JumpTo("a"));
        Assert.Empty(_view.Targets);
    }

    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(1023, "1023 B")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(1048575, "1.0 MB")]
    [InlineData(20971520, "20 MB")]
    [InlineData(long.MaxValue, "8.0 EB")]
    public void Sizes_are_short(long bytes, string expected) => Assert.Equal(expected, SizeText.Format(bytes));

    private static FileEntry File(string name) => new() { Name = name, Size = 1 };

    private static FileEntry Folder(string name) => new() { Name = name, IsFolder = true };
}
