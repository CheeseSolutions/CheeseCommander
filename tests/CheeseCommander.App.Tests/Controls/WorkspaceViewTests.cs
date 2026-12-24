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
        var path = PathBox(Left);
        View.EditPath();
        Assert.True(path.IsFocused);
        path.Text = Path.Combine(Home, "dir", "a.txt");
        Press(PhysicalKey.Enter);
        await TestWindow.UntilAsync(() => Left.Current.Folder.Name == "dir");
        Assert.Equal("a.txt", Left.Current.Browser.View.Current!.Name);
        Assert.True(HasFocus(Left));

        Assert.False(path.IsVisible);

        View.EditPath();
        path.Text = "nope";
        Press(PhysicalKey.Enter);
        await TestWindow.UntilAsync(() => Left.Current.Browser.Problem is not null);
        Assert.Equal("dir", Left.Current.Folder.Name);
        Assert.True(View.ViewOf(Left).FindControl<Control>("ProblemIcon")!.IsVisible);
    }

    [AvaloniaFact]
    public async Task A_click_on_a_folder_of_the_path_goes_there()
    {
        await _app.OpenAsync("dir");
        Dispatcher.UIThread.RunJobs();
        Click(CenterOf(PathPart(Left, "files")));
        await TestWindow.UntilAsync(() => Left.Current.Folder.Path == Home);
        Assert.Equal("dir", Left.Current.Browser.View.Current!.Name);
        Assert.False(PathBox(Left).IsVisible);
        Assert.True(HasFocus(Left));
    }

    [AvaloniaFact]
    public async Task A_double_click_on_the_path_edits_it_and_stays_in_the_folder()
    {
        await _app.OpenAsync("dir", "a.txt");
        Dispatcher.UIThread.RunJobs();
        var at = CenterOf(PathPart(Left, "files"));
        Click(at);
        Click(at);
        Assert.True(PathBox(Left).IsFocused);
        Assert.Equal(Path.Combine(Home, "dir"), PathBox(Left).Text);
        await TestWindow.UntilAsync(() => Left.Current.Browser.View.Current?.Name == "a.txt");
        Assert.Equal("dir", Left.Current.Folder.Name);
        Assert.True(PathBox(Left).IsFocused);

        Press(PhysicalKey.Escape);
        Assert.False(PathBox(Left).IsVisible);
        Assert.True(HasFocus(Left));
    }

    [AvaloniaFact]
    public async Task Dragged_files_show_what_a_drop_does_and_are_copied()
    {
        var inWindow = PaneView.DragsInWindow;
        PaneView.DragsInWindow = true;
        try
        {
            File.WriteAllText(_app.In("b.txt"), "b");
            await _app.OpenAsync("");
            Workspace.Activate(Right);
            await _app.OpenAsync("dir");
            Dispatcher.UIThread.RunJobs();
            var row = Left.Current.Browser.View.Rows.ToList().FindIndex(r => r.Name == "b.txt");
            var from = List(Left).TranslatePoint(new Point(40, FileList.HeaderHeight + ((row + 0.5) * FileList.RowHeight)), Window)!.Value;

            // It is there already.
            Window.MouseDown(from, MouseButton.Left);
            Window.MouseMove(from + new Vector(10, 0));
            Window.MouseMove(CenterOf(List(Left)));
            Assert.Equal("No", View.ViewOf(Left).Cursor?.ToString());

            Window.MouseMove(CenterOf(List(Right)));
            Assert.Equal("DragCopy", View.ViewOf(Left).Cursor?.ToString());
            Assert.Equal(-1, List(Right).DropRow);
            Window.KeyPressQwerty(PhysicalKey.ShiftLeft, RawInputModifiers.None);
            Assert.Equal("DragMove", View.ViewOf(Left).Cursor?.ToString());
            Window.KeyReleaseQwerty(PhysicalKey.ShiftLeft, RawInputModifiers.Shift);
            Assert.Equal("DragCopy", View.ViewOf(Left).Cursor?.ToString());

            // Escape gives up.
            Press(PhysicalKey.Escape);
            Assert.Null(View.ViewOf(Left).Cursor);
            Assert.Null(List(Right).DropRow);
            Window.MouseUp(CenterOf(List(Right)), MouseButton.Left);

            // Elsewhere on the row: a press at the same place would be a double click.
            from += new Vector(80, 0);
            Window.MouseDown(from, MouseButton.Left);
            Window.MouseMove(from + new Vector(10, 0));
            Window.MouseMove(CenterOf(List(Right)));
            Window.MouseUp(CenterOf(List(Right)), MouseButton.Left);
            Assert.Null(View.ViewOf(Left).Cursor);
            await TestWindow.UntilAsync(() => File.Exists(_app.In("dir/b.txt")));
            Assert.True(File.Exists(_app.In("b.txt")));
        }
        finally
        {
            PaneView.DragsInWindow = inWindow;
        }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Marked_files_are_dragged_out_of_an_archive(bool dragsInWindow)
    {
        var inWindow = PaneView.DragsInWindow;
        PaneView.DragsInWindow = dragsInWindow;
        try
        {
            using (var zip = System.IO.Compression.ZipFile.Open(_app.In("a.zip"), System.IO.Compression.ZipArchiveMode.Create))
            {
                foreach (var name in new[] { "one", "sub/two", "three" }) zip.CreateEntry(name);
            }
            var archive = EntryPath.RootOf(EntryPath.Local(_app.In("a.zip")));
            Assert.True(await Left.Current.Browser.OpenAsync(archive));
            Workspace.Activate(Right);
            await _app.OpenAsync("dir");
            Left.Current.Browser.View.MarkFiles("one", mark: true);
            var rows = Left.Current.Browser.View.Rows.ToList();
            Left.Current.Browser.View.ToggleMark(rows.FindIndex(r => r.Name == "sub"));
            Dispatcher.UIThread.RunJobs();
            var from = List(Left).TranslatePoint(new Point(40, FileList.HeaderHeight + ((rows.FindIndex(r => r.Name == "one") + 0.5) * FileList.RowHeight)), Window)!.Value;

            Window.MouseDown(from, MouseButton.Left);
            Window.MouseMove(from + new Vector(10, 0));
            // Archives cannot be changed, and other apps cannot read what is in them.
            Window.MouseMove(CenterOf(List(Left)));
            Assert.Equal("No", View.ViewOf(Left).Cursor?.ToString());
            Window.MouseMove(new Point(-50, -50));
            Assert.Equal("No", View.ViewOf(Left).Cursor?.ToString());
            Window.MouseMove(CenterOf(List(Right)), RawInputModifiers.Shift);
            Assert.Equal("DragCopy", View.ViewOf(Left).Cursor?.ToString());
            Window.MouseUp(CenterOf(List(Right)), MouseButton.Left, RawInputModifiers.Shift);

            await TestWindow.UntilAsync(() => File.Exists(_app.In("dir/sub/two")) && File.Exists(_app.In("dir/one")));
            await TestWindow.UntilAsync(() => _app.ViewModel.Operations.Operations.Count == 0);
            Assert.False(File.Exists(_app.In("dir/three")));
            Assert.Null(View.ViewOf(Left).Cursor);
        }
        finally
        {
            PaneView.DragsInWindow = inWindow;
        }
    }

    [AvaloniaFact]
    public async Task The_mouse_goes_back_and_forward_in_the_pane_under_it()
    {
        await _app.OpenAsync("");
        await _app.OpenAsync("dir");
        Workspace.Activate(Right);
        Dispatcher.UIThread.RunJobs();

        Click(CenterOf(List(Left)), MouseButton.XButton1);
        await TestWindow.UntilAsync(() => Left.Current.Folder.Path == Home);
        Assert.Same(Left, Workspace.Active);
        Click(CenterOf(List(Left)), MouseButton.XButton2);
        await TestWindow.UntilAsync(() => Left.Current.Folder.Name == "dir");
        Assert.Equal(Home, Right.Current.Folder.Path);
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

    private TextBox PathBox(Pane pane) => View.ViewOf(pane).FindControl<TextBox>("PathBox")!;

    private Button PathPart(Pane pane, string name) =>
        View.ViewOf(pane).FindControl<StackPanel>("PathParts")!.Children.OfType<Button>().Last(b => (string?)b.Content == name);

    private bool HasFocus(Pane pane) => List(pane).IsFocused;

    private Point CenterOf(Visual visual) => visual.TranslatePoint(new Point(visual.Bounds.Width / 2, visual.Bounds.Height / 2), Window)!.Value;

    private void Press(PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None) => _app.Press(key, modifiers);

    private void Click(Point point, MouseButton button = MouseButton.Left)
    {
        Window.MouseDown(point, button);
        Window.MouseUp(point, button);
        Dispatcher.UIThread.RunJobs();
    }
}
