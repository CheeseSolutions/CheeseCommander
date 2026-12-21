using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using CheeseCommander.App.Controls;
using CheeseCommander.Core.Files;
using CheeseCommander.Core.Listing;

namespace CheeseCommander.App.Tests.Controls;

/// <summary>The list in a window, with real key presses and clicks.</summary>
public sealed class FileListTests
{
    private readonly FolderView _view = new();
    private readonly FileList _list;
    private readonly Window _window;

    public FileListTests()
    {
        _view.Show([.. Enumerable.Range(0, 100).Select(i => new FileEntry { Name = $"f{i}.txt", Size = i })], hasUp: true);
        _list = new FileList { View = _view };
        _window = new Window { Width = 500, Height = FileList.HeaderHeight + (10 * FileList.RowHeight), Content = _list };
        _window.Show();
        _list.Focus();
    }

    [AvaloniaFact]
    public void The_keys_move_the_cursor_and_scroll()
    {
        Assert.Equal(10, _list.PageSize);
        Press(PhysicalKey.ArrowDown);
        Assert.Equal((1, 0), (_view.Cursor, _list.Top));
        Press(PhysicalKey.PageDown);
        Assert.Equal((11, 2), (_view.Cursor, _list.Top));
        Press(PhysicalKey.End);
        Assert.Equal((100, 91), (_view.Cursor, _list.Top));
        Press(PhysicalKey.Home);
        Assert.Equal((0, 0), (_view.Cursor, _list.Top));
    }

    [AvaloniaFact]
    public void Insert_and_shift_mark_while_moving_and_space_stays()
    {
        Press(PhysicalKey.ArrowDown);
        Press(PhysicalKey.Insert);
        Press(PhysicalKey.ArrowDown, RawInputModifiers.Shift);
        Press(PhysicalKey.Space);
        Assert.Equal(["f0.txt", "f1.txt", "f2.txt"], _view.Targets.Select(t => t.Name));
        Assert.Equal(3, _view.Cursor);
    }

    [AvaloniaFact]
    public void Typing_jumps()
    {
        _window.KeyTextInput("f");
        _window.KeyTextInput("4");
        _window.KeyTextInput("2");
        Assert.Equal("f42.txt", _view.Current!.Name);
    }

    [AvaloniaFact]
    public void Enter_is_passed_on()
    {
        var calls = new List<string>();
        _list.Opened += entry => calls.Add(entry.Name);
        Press(PhysicalKey.Enter);
        Assert.Equal([".."], calls);
    }

    [AvaloniaFact]
    public void The_mouse_picks_marks_sorts_and_scrolls()
    {
        Click(row: 3);
        Assert.Equal((3, 0), (_view.Cursor, _view.MarkedCount));
        Click(row: 5, RawInputModifiers.Shift);
        Assert.Equal((5, 3), (_view.Cursor, _view.MarkedCount));
        Click(row: 4, RawInputModifiers.Control);
        Assert.Equal((4, 2), (_view.Cursor, _view.MarkedCount));

        _window.MouseWheel(new Point(50, 100), new Vector(0, -1));
        Assert.Equal((4, 3), (_view.Cursor, _list.Top));

        _window.MouseDown(new Point(20, 10), MouseButton.Left);
        _window.MouseUp(new Point(20, 10), MouseButton.Left);
        Assert.True(_view.Order.Descending);
    }

    [AvaloniaFact]
    public void The_mouse_drags_the_marked_rows_or_the_one_it_took()
    {
        var dragged = new List<string>();
        _list.DragStarted += (_, entries) => dragged.Add(string.Join(' ', entries.Select(e => e.Name)));
        _view.ToggleMark(1);
        _view.ToggleMark(2);
        Drag(row: 2);
        Drag(row: 4);
        Drag(row: 0);
        Assert.Equal(["f0.txt f1.txt", "f3.txt"], dragged);
    }

    private void Drag(int row)
    {
        var point = new Point(50, FileList.HeaderHeight + ((row + 0.5) * FileList.RowHeight));
        _window.MouseDown(point, MouseButton.Left);
        _window.MouseMove(point + new Vector(2, 0));
        _window.MouseMove(point + new Vector(20, 0));
        _window.MouseMove(point + new Vector(40, 0));
        _window.MouseUp(point + new Vector(40, 0), MouseButton.Left);
    }

    private void Press(PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        _window.KeyPressQwerty(key, modifiers);
        _window.KeyReleaseQwerty(key, modifiers);
    }

    private void Click(int row, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        var point = new Point(50, FileList.HeaderHeight + ((row + 0.5) * FileList.RowHeight));
        _window.MouseDown(point, MouseButton.Left, modifiers);
        _window.MouseUp(point, MouseButton.Left, modifiers);
    }
}
