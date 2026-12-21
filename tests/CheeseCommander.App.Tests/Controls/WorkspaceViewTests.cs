using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CheeseCommander.App.Controls;
using CheeseCommander.Core.Files;
using CheeseCommander.Core.Listing;
using CheeseCommander.Core.Workspaces;

namespace CheeseCommander.App.Tests.Controls;

/// <summary>Panes and tabs in a window, over a real temporary folder.</summary>
public sealed class WorkspaceViewTests : IDisposable
{
    private readonly string _home = Directory.CreateTempSubdirectory("cheesecommander-tests-").FullName;
    private readonly Workspace _workspace;
    private readonly WorkspaceView _view;
    private readonly Window _window;

    public WorkspaceViewTests()
    {
        Directory.CreateDirectory(Path.Combine(_home, "dir"));
        File.WriteAllText(Path.Combine(_home, "dir", "a.txt"), "");
        _workspace = Workspace.Create(new LocalFileSystem(), action => Dispatcher.UIThread.Post(action), null, EntryPath.Local(_home));
        _view = new WorkspaceView { Workspace = _workspace };
        _window = new Window { Width = 900, Height = 500, Content = _view };
        _window.Show();
        Dispatcher.UIThread.RunJobs();
    }

    private Pane Left => _workspace.Panes.First();

    private Pane Right => _workspace.Panes.Last();

    [AvaloniaFact]
    public void Tab_and_clicks_change_the_active_pane()
    {
        Assert.True(HasFocus(Left));
        Press(PhysicalKey.Tab);
        Assert.Same(Right, _workspace.Active);
        Assert.True(HasFocus(Right));
        Assert.Contains("active", _view.ViewOf(Right).Classes);

        Click(CenterOf(List(Left)));
        Assert.Same(Left, _workspace.Active);
        Assert.DoesNotContain("active", _view.ViewOf(Right).Classes);
    }

    [AvaloniaFact]
    public void A_new_pane_takes_the_focus_and_the_others_keep_their_views()
    {
        var left = _view.ViewOf(Left);
        var added = _workspace.Split(Right, down: true);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(left, _view.ViewOf(Left));
        Assert.True(HasFocus(added));

        _workspace.Close(added);
        Dispatcher.UIThread.RunJobs();
        Assert.True(HasFocus(_workspace.Active));
        Assert.Equal(2, _view.GetVisualDescendants().OfType<PaneView>().Count());
    }

    [AvaloniaFact]
    public void The_keys_add_switch_and_close_tabs()
    {
        var first = Left.Current;
        Press(PhysicalKey.T, RawInputModifiers.Control);
        Assert.Equal(2, Left.Tabs.Count);
        Assert.Equal(2, Tabs(Left).Children.Count);
        Press(PhysicalKey.Tab, RawInputModifiers.Control);
        Assert.Same(first, Left.Current);
        Press(PhysicalKey.W, RawInputModifiers.Control);
        Assert.Single(Left.Tabs);
        Assert.NotSame(first, Left.Current);
    }

    [AvaloniaFact]
    public void A_tab_is_dragged_to_the_other_pane()
    {
        var tab = _workspace.AddTab(Left);
        Dispatcher.UIThread.RunJobs();
        var from = CenterOf(Tabs(Left).Children[1].GetVisualDescendants().OfType<TextBlock>().First());

        _window.MouseDown(from, MouseButton.Left);
        _window.MouseMove(from + new Vector(30, 5));
        _window.MouseMove(CenterOf(List(Right)));
        Assert.Contains("drop", _view.ViewOf(Right).Classes);
        _window.MouseUp(CenterOf(List(Right)), MouseButton.Left);

        Assert.Single(Left.Tabs);
        Assert.Same(tab, Right.Tabs[^1]);
        Assert.Same(Right, _workspace.Active);
        Assert.DoesNotContain("drop", _view.ViewOf(Right).Classes);
        Assert.Equal(2, Tabs(Right).Children.Count);
    }

    [AvaloniaFact]
    public void A_tab_dropped_at_the_edge_of_the_only_pane_splits_it()
    {
        _workspace.Close(Right);
        var tab = _workspace.AddTab(Left);
        Dispatcher.UIThread.RunJobs();
        var pane = Left;
        var from = CenterOf(Tabs(pane).Children[1].GetVisualDescendants().OfType<TextBlock>().First());

        // The middle of its own list is not a place to drop it.
        _window.MouseDown(from, MouseButton.Left);
        _window.MouseMove(CenterOf(List(pane)));
        Assert.DoesNotContain("drop", _view.ViewOf(pane).Classes);

        var edge = List(pane).TranslatePoint(new Point(List(pane).Bounds.Width - 20, 200), _window)!.Value;
        _window.MouseMove(edge);
        Assert.Contains("drop", _view.ViewOf(pane).Classes);
        _window.MouseUp(edge, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Same(pane, Left);
        Assert.Single(pane.Tabs);
        Assert.Same(tab, Assert.Single(Right.Tabs));
        Assert.True(HasFocus(Right));
        Assert.DoesNotContain("drop", _view.ViewOf(pane).Classes);
    }

    [AvaloniaFact]
    public async Task A_typed_path_is_opened_and_a_wrong_one_explained()
    {
        var path = _view.ViewOf(Left).FindControl<TextBox>("PathBox")!;
        path.Focus();
        path.Text = Path.Combine(_home, "dir", "a.txt");
        Press(PhysicalKey.Enter);
        await UntilAsync(() => Left.Current.Folder.Name == "dir");
        Assert.Equal("a.txt", Left.Current.Browser.View.Current!.Name);
        Assert.True(HasFocus(Left));

        path.Focus();
        path.Text = "nope";
        Press(PhysicalKey.Enter);
        await UntilAsync(() => Left.Current.Browser.Problem is not null);
        Assert.Equal("dir", Left.Current.Folder.Name);
        Assert.True(_view.ViewOf(Left).FindControl<Control>("ProblemIcon")!.IsVisible);
    }

    [AvaloniaFact]
    public void Typed_paths_are_read_like_a_shell_does()
    {
        var current = EntryPath.Local(_home);
        Assert.Equal(current.Child("dir"), PathInput.Resolve(" dir ", current));
        Assert.Equal(current.Parent, PathInput.Resolve("..", current));
        Assert.Equal(EntryPath.Local(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), PathInput.Resolve("~", current));
        Assert.Null(PathInput.Resolve(" ", current));
    }

    public void Dispose()
    {
        _workspace.Dispose();
        Directory.Delete(_home, recursive: true);
    }

    private static async Task UntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++) await Task.Delay(25, TestContext.Current.CancellationToken);
        Assert.True(condition());
    }

    private FileList List(Pane pane) => _view.ViewOf(pane).FindControl<FileList>("Files")!;

    private StackPanel Tabs(Pane pane) => _view.ViewOf(pane).FindControl<StackPanel>("TabStrip")!;

    private bool HasFocus(Pane pane) => List(pane).IsFocused;

    private Point CenterOf(Visual visual) => visual.TranslatePoint(new Point(visual.Bounds.Width / 2, visual.Bounds.Height / 2), _window)!.Value;

    private void Press(PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        _window.KeyPressQwerty(key, modifiers);
        _window.KeyReleaseQwerty(key, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    private void Click(Point point)
    {
        _window.MouseDown(point, MouseButton.Left);
        _window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }
}
