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
    private readonly TestWindow _app = new();

    private string Home => _app.Folder;

    private Workspace Workspace => _app.ViewModel.Workspace;

    private WorkspaceView View => _app.Window.FindControl<WorkspaceView>("WorkspaceView")!;

    private MainWindow Window => _app.Window;

    private Pane Left => Workspace.Panes.First();

    private Pane Right => Workspace.Panes.Last();

    [AvaloniaFact]
    public void Tab_and_clicks_change_the_active_pane()
    {
        Assert.True(HasFocus(Left));
        Press(PhysicalKey.Tab);
        Assert.Same(Right, Workspace.Active);
        Assert.True(HasFocus(Right));
        Assert.Contains("active", View.ViewOf(Right).Classes);

        Click(CenterOf(List(Left)));
        Assert.Same(Left, Workspace.Active);
        Assert.DoesNotContain("active", View.ViewOf(Right).Classes);
    }

    [AvaloniaFact]
    public void A_new_pane_takes_the_focus_and_the_others_keep_theirViews()
    {
        var left = View.ViewOf(Left);
        var added = Workspace.Split(Right, down: true);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(left, View.ViewOf(Left));
        Assert.True(HasFocus(added));

        Workspace.Close(added);
        Dispatcher.UIThread.RunJobs();
        Assert.True(HasFocus(Workspace.Active));
        Assert.Equal(2, View.GetVisualDescendants().OfType<PaneView>().Count());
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
        var tab = Workspace.AddTab(Left);
        Dispatcher.UIThread.RunJobs();
        var from = CenterOf(Tabs(Left).Children[1].GetVisualDescendants().OfType<TextBlock>().First());

        Window.MouseDown(from, MouseButton.Left);
        Window.MouseMove(from + new Vector(30, 5));
        Window.MouseMove(CenterOf(List(Right)));
        Assert.Contains("drop", View.ViewOf(Right).Classes);
        Window.MouseUp(CenterOf(List(Right)), MouseButton.Left);

        Assert.Single(Left.Tabs);
        Assert.Same(tab, Right.Tabs[^1]);
        Assert.Same(Right, Workspace.Active);
        Assert.DoesNotContain("drop", View.ViewOf(Right).Classes);
        Assert.Equal(2, Tabs(Right).Children.Count);
    }

    [AvaloniaFact]
    public void A_tab_dropped_at_the_edge_of_the_only_pane_splits_it()
    {
        Workspace.Close(Right);
        var tab = Workspace.AddTab(Left);
        Dispatcher.UIThread.RunJobs();
        var pane = Left;
        var from = CenterOf(Tabs(pane).Children[1].GetVisualDescendants().OfType<TextBlock>().First());

        // The middle of its own list is not a place to drop it.
        Window.MouseDown(from, MouseButton.Left);
        Window.MouseMove(CenterOf(List(pane)));
        Assert.DoesNotContain("drop", View.ViewOf(pane).Classes);

        var edge = List(pane).TranslatePoint(new Point(List(pane).Bounds.Width - 20, 200), Window)!.Value;
        Window.MouseMove(edge);
        Assert.Contains("drop", View.ViewOf(pane).Classes);
        Window.MouseUp(edge, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Same(pane, Left);
        Assert.Single(pane.Tabs);
        Assert.Same(tab, Assert.Single(Right.Tabs));
        Assert.True(HasFocus(Right));
        Assert.DoesNotContain("drop", View.ViewOf(pane).Classes);
    }

    [AvaloniaFact]
    public async Task A_typed_path_is_opened_and_a_wrong_one_explained()
    {
        var path = View.ViewOf(Left).FindControl<TextBox>("PathBox")!;
        path.Focus();
        path.Text = Path.Combine(Home, "dir", "a.txt");
        Press(PhysicalKey.Enter);
        await TestWindow.UntilAsync(() => Left.Current.Folder.Name == "dir");
        Assert.Equal("a.txt", Left.Current.Browser.View.Current!.Name);
        Assert.True(HasFocus(Left));

        path.Focus();
        path.Text = "nope";
        Press(PhysicalKey.Enter);
        await TestWindow.UntilAsync(() => Left.Current.Browser.Problem is not null);
        Assert.Equal("dir", Left.Current.Folder.Name);
        Assert.True(View.ViewOf(Left).FindControl<Control>("ProblemIcon")!.IsVisible);
    }

    [AvaloniaFact]
    public void Typed_paths_are_read_like_a_shell_does()
    {
        var current = EntryPath.Local(Home);
        Assert.Equal(current.Child("dir"), PathInput.Resolve(" dir ", current));
        Assert.Equal(current.Parent, PathInput.Resolve("..", current));
        Assert.Equal(EntryPath.Local(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), PathInput.Resolve("~", current));
        Assert.Null(PathInput.Resolve(" ", current));
    }

    public void Dispose() => _app.Dispose();

    private FileList List(Pane pane) => View.ViewOf(pane).FindControl<FileList>("Files")!;

    private StackPanel Tabs(Pane pane) => View.ViewOf(pane).FindControl<StackPanel>("TabStrip")!;

    private bool HasFocus(Pane pane) => List(pane).IsFocused;

    private Point CenterOf(Visual visual) => visual.TranslatePoint(new Point(visual.Bounds.Width / 2, visual.Bounds.Height / 2), Window)!.Value;

    private void Press(PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None) => _app.Press(key, modifiers);

    private void Click(Point point)
    {
        Window.MouseDown(point, MouseButton.Left);
        Window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }
}
