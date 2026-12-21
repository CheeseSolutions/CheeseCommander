using CheeseCommander.Core.Files;
using CheeseCommander.Core.Tests.Listing;
using CheeseCommander.Core.Workspaces;

namespace CheeseCommander.Core.Tests.Workspaces;

public sealed class WorkspaceTests : IDisposable
{
    private static readonly EntryPath Home = EntryPath.Local(Path.Join(Path.GetTempPath(), "home"));

    private readonly FakeFiles _files = new();
    private readonly Workspace _workspace;

    public WorkspaceTests()
    {
        _files.Folders[Home] = ["a"];
        _workspace = Create(null);
    }

    private Pane Left => _workspace.Panes.First();

    private Pane Right => _workspace.Panes.Last();

    [Fact]
    public void Starts_with_two_panes_side_by_side()
    {
        Assert.False(Assert.IsType<Split>(_workspace.Root).IsDown);
        Assert.Equal(2, _workspace.Panes.Count());
        Assert.Equal((Left, Right), (_workspace.Active, _workspace.Target));
    }

    [Fact]
    public void The_target_is_the_pane_used_before()
    {
        var (left, right) = (Left, Right);
        var third = _workspace.Split(right, down: true);
        Assert.Equal([left, right, third], _workspace.Panes);
        Assert.Equal((third, left), (_workspace.Active, _workspace.Target));

        _workspace.Activate(right);
        Assert.Equal((right, third), (_workspace.Active, _workspace.Target));
        _workspace.Cycle(1);
        Assert.Equal((third, right), (_workspace.Active, _workspace.Target));
        _workspace.Cycle(1);
        Assert.Equal(left, _workspace.Active);
    }

    [Fact]
    public void Closing_gives_the_space_to_the_neighbour_and_keeps_the_last_pane()
    {
        var (left, right) = (Left, Right);
        var third = _workspace.Split(right, down: true);
        _workspace.Close(right);
        Assert.Equal([left, third], _workspace.Panes);
        _workspace.Close(left);
        Assert.Same(third, _workspace.Root);
        Assert.Null(third.Parent);
        Assert.Null(_workspace.Target);
        _workspace.Close(third);
        _workspace.CloseTab(third, third.Current);
        Assert.Same(third, _workspace.Active);
    }

    [Fact]
    public void Tabs_open_next_to_the_current_one_and_close_to_their_neighbour()
    {
        var pane = Left;
        var first = pane.Current;
        var last = _workspace.AddTab(pane);
        pane.Show(first);
        var middle = _workspace.AddTab(pane);
        Assert.Equal([first, middle, last], pane.Tabs);

        _workspace.CloseTab(pane, middle);
        Assert.Same(last, pane.Current);
        pane.Cycle(1);
        Assert.Same(first, pane.Current);
        _workspace.CloseTab(pane, last);
        Assert.Same(first, pane.Current);
    }

    [Fact]
    public void Tabs_move_within_and_between_panes()
    {
        var (left, right) = (Left, Right);
        var a = left.Current;
        var b = _workspace.AddTab(left);
        _workspace.MoveTab(left, a, left, 2);
        Assert.Equal([b, a], left.Tabs);

        _workspace.MoveTab(left, b, right, 0);
        Assert.Equal([a], left.Tabs);
        Assert.Same(b, right.Tabs[0]);
        Assert.Same(b, right.Current);
        Assert.Same(right, _workspace.Active);

        // Its last tab takes the pane with it, but is not closed itself.
        _workspace.MoveTab(left, a, right, 9);
        Assert.Same(right, _workspace.Root);
        Assert.Same(a, right.Tabs[^1]);
    }

    [Fact]
    public void The_layout_comes_back()
    {
        var third = _workspace.Split(Right, down: true);
        ((Split)_workspace.Root).Share = 0.3;
        _workspace.AddTab(third);
        third.Current.Browser.View.SetOrder(new EntryOrder(SortColumn.Size, Descending: true));
        _workspace.Activate(Left);

        using var again = Create(_workspace.Save());

        var root = Assert.IsType<Split>(again.Root);
        Assert.Equal((false, 0.3), (root.IsDown, root.Share));
        Assert.True(Assert.IsType<Split>(root.Second).IsDown);
        Assert.Same(again.Panes.First(), again.Active);
        var pane = again.Panes.Last();
        Assert.Equal(2, pane.Tabs.Count);
        Assert.Same(pane.Tabs[1], pane.Current);
        Assert.Equal(new EntryOrder(SortColumn.Size, Descending: true), pane.Current.Browser.View.Order);
        Assert.Equal(Home, pane.Current.Folder);
    }

    [Fact]
    public void A_damaged_layout_is_repaired()
    {
        using var empty = Create(new LayoutState());
        Assert.Equal(2, empty.Panes.Count());

        using var half = Create(new LayoutState
        {
            First = new LayoutState { Tabs = [new TabState(Home.Path), new TabState("relative")], CurrentTab = 7 },
            Second = new LayoutState { Tabs = [] },
        });
        Assert.Single(Assert.IsType<Pane>(half.Root).Tabs);
    }

    [Fact]
    public async Task A_tab_opens_when_it_is_needed_and_finds_a_folder_that_exists()
    {
        Assert.Equal(0, _files.Watches);
        using var workspace = Create(new LayoutState { Tabs = [new TabState(Home.Child("gone").Child("deeper").Path)] });
        await workspace.Active.Current.EnsureOpenAsync();
        Assert.Equal(Home, workspace.Active.Current.Folder);
        Assert.Null(workspace.Active.Current.Browser.Problem);
    }

    public void Dispose() => _workspace.Dispose();

    private Workspace Create(LayoutState? state) => Workspace.Create(_files, action => action(), state, Home);
}
