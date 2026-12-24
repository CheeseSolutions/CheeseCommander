using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CheeseCommander.App.Commands;
using CheeseCommander.App.Controls;
using CheeseCommander.App.Dialogs;
using CheeseCommander.App.Operations;
using CheeseCommander.App.Terminal;
using CheeseCommander.App.Viewing;
using CheeseCommander.Core.Commands;
using CheeseCommander.Core.Listing;

namespace CheeseCommander.App.Tests;

/// <summary>The commands in the real window, from the key press to the files on the disk.</summary>
public sealed class CommandTests : IDisposable
{
    private readonly TestWindow _app = new();

    private Core.Files.EntryPath Local(string path) => Core.Files.EntryPath.Local(_app.In(path));

    private FolderView View => _app.ViewModel.Workspace.Active.Current.Browser.View;

    [AvaloniaFact]
    public async Task Alt_enter_shows_and_changes_the_permissions()
    {
        if (OperatingSystem.IsWindows()) return;
        const UnixFileMode Mine = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        File.WriteAllText(_app.In("dir/b.txt"), "12345");
        File.SetUnixFileMode(_app.In("dir/a.txt"), Mine);
        File.SetUnixFileMode(_app.In("dir/b.txt"), Mine | UnixFileMode.GroupRead);
        await _app.OpenAsync("dir");
        View.MarkAll();
        _app.Press(PhysicalKey.Enter, RawInputModifiers.Alt);
        await TestWindow.UntilAsync(() => _app.Dialog is { Properties: not null });

        var properties = _app.Dialog.Properties!;
        Assert.Contains(properties.Rows, r => r is { Name: "Size", Value: "5 B (5 bytes)" });
        Assert.Contains(properties.Rows, r => r.Name == "Owner" && r.Value.StartsWith(Environment.UserName, StringComparison.Ordinal));
        Assert.Equal([true, true, false, null, false, false, false, false, false], properties.Boxes.Select(b => b.Value));
        // Only this one is touched: the group's permission stays different.
        properties.Boxes[2].Value = true;
        _app.Press(PhysicalKey.Enter);
        await TestWindow.UntilAsync(() => _app.ViewModel.Status == "Changed the permissions of 2 items");
        Assert.Equal(Mine | UnixFileMode.UserExecute, File.GetUnixFileMode(_app.In("dir/a.txt")));
        Assert.Equal(Mine | UnixFileMode.UserExecute | UnixFileMode.GroupRead, File.GetUnixFileMode(_app.In("dir/b.txt")));
    }

    [AvaloniaFact]
    public async Task The_size_of_a_folder_is_counted_while_its_properties_are_open()
    {
        if (OperatingSystem.IsWindows()) return;
        File.WriteAllText(_app.In("dir/a.txt"), new string('x', 1500));
        await _app.OpenAsync("", "dir");
        _app.Press(PhysicalKey.Enter, RawInputModifiers.Alt);
        await TestWindow.UntilAsync(() => _app.Dialog is { Properties: not null });
        await TestWindow.UntilAsync(() => _app.Dialog.Properties!.Rows.Any(r => r.Value.Contains("(1,500 bytes)", StringComparison.Ordinal)));
        Assert.True(_app.Dialog.Properties!.CanChangeBelow);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        _app.Press(PhysicalKey.Escape);
        Assert.Null(_app.ViewModel.Dialogs.Current);
    }

    [AvaloniaFact]
    public async Task Open_with_offers_apps_and_another_program()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Windows and macOS ask themselves.");
        await _app.OpenAsync("dir", "a.txt");
        _app.Press(PhysicalKey.Enter, RawInputModifiers.Control | RawInputModifiers.Shift);
        await TestWindow.UntilAsync(() => _app.ViewModel.PaletteOpen);
        _app.ViewModel.Palette.Query = "another program";
        Assert.Equal("Another program…", _app.ViewModel.Palette.Rows[0].Name);
        _app.Press(PhysicalKey.Enter);
        Assert.Equal("Open with another program", _app.Dialog.Title);
        _app.Dialog.Input = "sh -c \"cp $1 $1.opened\" sh";
        _app.Dialog.ChooseDefault();
        await TestWindow.UntilAsync(() => File.Exists(_app.In("dir/a.txt.opened")));

        // The palette has the commands again, and did not remember the choice.
        _app.ViewModel.OpenPalette();
        Assert.True(_app.ViewModel.Palette.Rows.Count > 40);
        Assert.Empty(_app.Settings.RecentCommands);
    }

    [AvaloniaFact]
    public void Every_default_key_belongs_to_one_command_and_can_be_in_a_menu()
    {
        var keys = _app.ViewModel.Keymap.Commands.SelectMany(c => c.Keys).ToList();
        Assert.Equal(keys.Count, keys.Distinct().Count());
        Assert.All(keys, key => Assert.True(key.Problem is null && KeyNames.ToGesture(key) is not null, key.ToString()));
        Assert.Equal(keys.Count, _app.ViewModel.Keymap.Commands.Sum(c => _app.ViewModel.Keymap.KeysOf(c).Count));
    }

    [AvaloniaFact]
    public async Task F5_copies_to_the_other_pane()
    {
        Directory.CreateDirectory(_app.In("to"));
        _app.ViewModel.Workspace.Cycle(1);
        await _app.OpenAsync("to");
        _app.ViewModel.Workspace.Cycle(1);
        await _app.OpenAsync("", "dir");

        _app.Press(PhysicalKey.F5);
        Assert.Equal(_app.In("to/dir"), _app.Dialog.Input);
        _app.Press(PhysicalKey.Enter);
        await TestWindow.UntilAsync(() => _app.ViewModel.Status == "Finished copying 'dir'");
        Assert.True(File.Exists(_app.In("to/dir/a.txt")));
        // The other pane shows it, and the keys work the list again.
        Assert.Contains(_app.ViewModel.Workspace.Target!.Current.Browser.View.Rows, r => r.Name == "dir");
        Assert.IsType<FileList>(_app.Window.FocusManager!.GetFocusedElement());
    }

    [AvaloniaFact]
    public async Task A_conflict_is_asked_in_the_window_and_skipping_is_the_default()
    {
        Directory.CreateDirectory(_app.In("to"));
        File.WriteAllText(_app.In("to/a.txt"), "old");
        File.WriteAllText(_app.In("dir/a.txt"), "new");
        await _app.OpenAsync("dir", "a.txt");

        foreach (var (overwrite, content) in new[] { (false, "old"), (true, "new") })
        {
            _app.Press(PhysicalKey.F5);
            _app.Dialog.Input = _app.In("to") + "/";
            _app.Dialog.ChooseDefault();
            await TestWindow.UntilAsync(() => _app.ViewModel.Dialogs.Current is { HasInput: false });
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            if (overwrite)
            {
                // Past "Keep both".
                _app.Press(PhysicalKey.ArrowRight);
                _app.Press(PhysicalKey.ArrowRight);
            }
            _app.Press(PhysicalKey.Enter);
            await TestWindow.UntilAsync(() => _app.ViewModel.Operations.Operations.Count == 0);
            Assert.Equal(content, File.ReadAllText(_app.In("to/a.txt")));
            var status = "Finished copying 'a.txt'" + (content == "old" ? ", 1 skipped" : "");
            await TestWindow.UntilAsync(() => _app.ViewModel.Status == status);
        }
    }

    [AvaloniaFact]
    public async Task Renaming_and_new_folders_keep_the_cursor_on_the_new_name()
    {
        await _app.OpenAsync("dir", "a.txt");
        _app.Press(PhysicalKey.F6, RawInputModifiers.Shift);
        Assert.Equal(("a.txt", 1), (_app.Dialog.Input, _app.Dialog.Selected));
        var input = _app.Window.GetVisualDescendants().OfType<DialogHost>().Single().GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "InputBox");
        Assert.True(input.IsFocused);
        input.Text = "x/y";
        _app.Press(PhysicalKey.Enter);
        Assert.NotNull(_app.Dialog.Problem);
        input.Text = "z.txt";
        _app.Press(PhysicalKey.Enter);
        await TestWindow.UntilAsync(() => View.Current!.Name == "z.txt");
        Assert.True(File.Exists(_app.In("dir/z.txt")));

        _app.Press(PhysicalKey.F7);
        input.Text = "z.txt";
        _app.Press(PhysicalKey.Enter);
        // The name is taken: the question comes back with the reason.
        await TestWindow.UntilAsync(() => _app.ViewModel.Dialogs.Current is { Problem: not null });
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        input.Text = "sub";
        _app.Press(PhysicalKey.Enter);
        await TestWindow.UntilAsync(() => View.Current!.Name == "sub");
        Assert.True(Directory.Exists(_app.In("dir/sub")));
    }

    [AvaloniaFact]
    public async Task Shift_delete_asks_and_escape_keeps_the_files()
    {
        await _app.OpenAsync("dir", "a.txt");
        _app.Press(PhysicalKey.Delete, RawInputModifiers.Shift);
        _app.Press(PhysicalKey.Escape);
        Assert.Null(_app.ViewModel.Dialogs.Current);
        Assert.True(File.Exists(_app.In("dir/a.txt")));

        _app.Press(PhysicalKey.Delete, RawInputModifiers.Shift);
        _app.Press(PhysicalKey.Enter);
        await TestWindow.UntilAsync(() => !File.Exists(_app.In("dir/a.txt")));
        await TestWindow.UntilAsync(() => View.Rows.Count == 1);
    }

    [AvaloniaFact]
    public async Task Delete_in_the_path_box_edits_the_text()
    {
        await _app.OpenAsync("dir", "a.txt");
        _app.Press(PhysicalKey.L, RawInputModifiers.Control);
        _app.Press(PhysicalKey.Delete);
        Assert.Null(_app.ViewModel.Dialogs.Current);
        Assert.Equal("", Assert.IsType<TextBox>(_app.Window.FocusManager!.GetFocusedElement()).Text);
    }

    [AvaloniaFact]
    public async Task Masks_mark_and_the_filter_narrows_the_list()
    {
        File.WriteAllText(_app.In("dir/b.jpg"), "");
        await _app.OpenAsync("dir");
        _app.Press(PhysicalKey.NumPadAdd);
        _app.Dialog.Input = "*.jpg";
        _app.Dialog.ChooseDefault();
        await TestWindow.UntilAsync(() => View.MarkedCount == 1);

        _app.Press(PhysicalKey.S, RawInputModifiers.Control);
        var filter = Assert.IsType<TextBox>(_app.Window.FocusManager!.GetFocusedElement());
        filter.Text = "a.t";
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(["..", "a.txt"], View.Rows.Select(r => r.Name));
        _app.Press(PhysicalKey.Escape);
        Assert.Equal(3, View.Rows.Count);
        Assert.IsType<FileList>(_app.Window.FocusManager.GetFocusedElement());
    }

    [AvaloniaFact]
    public async Task Hidden_files_are_shown_in_all_tabs_and_kept()
    {
        File.WriteAllText(_app.In(".hidden"), "");
        if (OperatingSystem.IsWindows()) File.SetAttributes(_app.In(".hidden"), FileAttributes.Hidden);
        await _app.OpenAsync("");
        Assert.DoesNotContain(View.Rows, r => r.Name == ".hidden");
        _app.Press(PhysicalKey.H, RawInputModifiers.Control);
        Assert.Contains(View.Rows, r => r.Name == ".hidden");
        _app.Press(PhysicalKey.T, RawInputModifiers.Control);
        Assert.True(View.ShowHidden);
        Assert.True(_app.Settings.ShowHidden);
    }

    [AvaloniaFact]
    public void A_shortcut_is_recorded_taken_from_another_command_and_saved()
    {
        _app.Press(PhysicalKey.K, RawInputModifiers.Control);
        var page = _app.ViewModel.Shortcuts;
        page.Search = "f7";
        Assert.Equal(["New folder", "Search for files"], page.Rows.Select(r => r.Name));
        var row = page.Rows[0];

        row.Record();
        _app.Press(PhysicalKey.K);
        Assert.NotNull(row.Problem);
        _app.Press(PhysicalKey.F5);
        Assert.True(row.CanTake);
        row.Take();
        Assert.Equal(["F7", "F5"], row.Keys.Select(k => k.Text));
        Assert.Equal(["F7", "F5"], _app.Settings.Shortcuts![AppCommands.NewFolder]);
        Assert.Null(_app.ViewModel.KeyBar.Single(i => i.Name == "Copy").Key);

        _app.Press(PhysicalKey.Escape);
        Assert.Equal(Page.None, _app.ViewModel.Page);
        _app.Press(PhysicalKey.F5);
        Assert.Equal("New folder", _app.Dialog.Title);
        _app.Press(PhysicalKey.Escape);

        page.ResetAll();
        Assert.Empty(_app.Settings.Shortcuts!);
        Assert.Equal("F5", _app.ViewModel.KeyBar.Single(i => i.Name == "Copy").Key);
    }

    [AvaloniaFact]
    public void A_right_click_offers_the_file_commands()
    {
        var list = _app.Window.GetVisualDescendants().OfType<FileList>().First();
        var row = list.TranslatePoint(new Point(60, FileList.HeaderHeight + (FileList.RowHeight * 1.5)), _app.Window)!.Value;
        _app.Window.MouseDown(row, MouseButton.Right);
        _app.Window.MouseUp(row, MouseButton.Right);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        var menu = Assert.IsType<MenuFlyout>(list.ContextFlyout);
        Assert.True(menu.IsOpen);
        Assert.Equal(1, list.View!.Cursor);
        var copy = menu.Items.OfType<MenuItem>().Single(i => (string?)i.Header == "Copy");
        Assert.True(copy.Bounds.Height > 10);
        copy.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal("Copy 'dir' to", _app.Dialog.Title);
    }

    [AvaloniaFact]
    public async Task The_places_menu_leads_to_drives_and_keeps_bookmarks()
    {
        await _app.OpenAsync("dir");
        var pane = _app.ViewModel.Workspace.Active;
        var drive = new CheeseCommander.Core.Places.Drive("disk_1", CheeseCommander.Core.Files.EntryPath.Local(_app.In("")), null);
        var bookmarks = new List<string> { "not a path" };
        var saved = 0;
        var places = new PlacesMenu(bookmarks, () => saved++) { ListDrives = () => Task.FromResult<IReadOnlyList<CheeseCommander.Core.Places.Drive>>([drive]) };

        var items = (await places.CreateAsync(pane)).Items.OfType<MenuItem>().ToList();
        Assert.Equal(["1  disk__1", "2  Home", "Bookmark 'dir'"], items.Select(i => i.Header));
        items[2].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal((_app.In("dir"), 1), (bookmarks[^1], saved));

        items = [.. (await places.CreateAsync(pane)).Items.OfType<MenuItem>()];
        Assert.StartsWith("3  dir", (string)items[2].Header!, StringComparison.Ordinal);
        items[3].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal(["not a path"], bookmarks);

        items[0].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await TestWindow.UntilAsync(() => pane.Current.Folder.Path == _app.Folder);
    }

    [AvaloniaFact]
    public async Task Alt_F2_opens_the_menu_of_the_last_pane()
    {
        _app.Press(PhysicalKey.F2, RawInputModifiers.Alt);
        Assert.Same(_app.ViewModel.Workspace.Panes.Last(), _app.ViewModel.Workspace.Active);
        await TestWindow.UntilAsync(() => _app.Window.GetVisualDescendants().OfType<MenuItem>().Any() || Avalonia.Controls.Primitives.OverlayLayer.GetOverlayLayer(_app.Window) is { Children.Count: > 0 });
    }

    [AvaloniaTheory]
    [InlineData(PhysicalKey.C, true)]
    [InlineData(PhysicalKey.X, false)]
    public async Task Files_go_over_the_clipboard(PhysicalKey key, bool stays)
    {
        Directory.CreateDirectory(_app.In("to"));
        await _app.OpenAsync("dir", "a.txt");
        _app.Press(key, RawInputModifiers.Control);
        await TestWindow.UntilAsync(() => _app.ViewModel.Status?.Contains("clipboard", StringComparison.Ordinal) == true);
        await _app.OpenAsync("to");
        _app.Press(PhysicalKey.V, RawInputModifiers.Control);
        await TestWindow.UntilAsync(() => _app.ViewModel.Status?.StartsWith("Finished", StringComparison.Ordinal) == true);
        Assert.True(File.Exists(_app.In("to/a.txt")));
        Assert.Equal(stays, File.Exists(_app.In("dir/a.txt")));
    }

    [AvaloniaFact]
    public void The_files_of_other_linux_file_managers_are_read()
    {
        if (OperatingSystem.IsWindows()) return;
        string[] paths = ["/tmp/50% #1?.txt", "/home/é ő/a+b&c"];
        var text = FileTransfer.GnomeText(paths, cut: true);
        Assert.StartsWith("cut\nfile:///tmp/50%25%20%231%3F.txt\n", text, StringComparison.Ordinal);
        Assert.Equal(paths, FileTransfer.PathsOfGnome(text));
        Assert.Empty(FileTransfer.PathsOfGnome("copy\nsftp://host/a"));
    }

    [AvaloniaFact]
    public async Task Dropped_files_are_moved_or_copied_and_those_that_are_there_stay()
    {
        var folder = CheeseCommander.Core.Files.EntryPath.Local(_app.In("dir"));
        File.WriteAllText(_app.In("b.txt"), "b");
        await _app.ViewModel.Files.PutAsync([Local("b.txt"), Local("dir/a.txt")], folder, move: true);
        Assert.False(File.Exists(_app.In("b.txt")));
        Assert.Equal(2, Directory.GetFiles(folder.Path).Length);
        await _app.ViewModel.Files.PutAsync([Local("dir/a.txt")], folder, move: false);
        Assert.Equal(3, Directory.GetFiles(folder.Path).Length);
    }

    [AvaloniaFact]
    public async Task The_search_finds_files_and_leads_to_one()
    {
        File.WriteAllText(_app.In("dir/b.txt"), "with cheese");
        await _app.OpenAsync("");
        _app.Press(PhysicalKey.F, RawInputModifiers.Control);
        var search = _app.ViewModel.Search;
        search.Names = "*.txt";
        _app.Press(PhysicalKey.Enter);
        await TestWindow.UntilAsync(() => !search.IsRunning && search.Hits.Count == 2);
        Assert.Equal(["a.txt", "b.txt"], search.Hits.Select(h => h.Name));
        Assert.Equal("dir", search.Hits[0].Folder);

        search.Text = "CHEESE";
        _app.Press(PhysicalKey.Enter);
        await TestWindow.UntilAsync(() => !search.IsRunning && search.Hits.Count == 1);
        Assert.Contains("1 found", search.Status, StringComparison.Ordinal);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        _app.Press(PhysicalKey.ArrowDown);
        _app.Press(PhysicalKey.Enter);
        await TestWindow.UntilAsync(() => View.Current?.Name == "b.txt");
        Assert.Equal(Page.None, _app.ViewModel.Page);
        Assert.IsType<FileList>(_app.Window.FocusManager!.GetFocusedElement());
    }

    [AvaloniaFact]
    public async Task F3_shows_a_file_and_lets_go_of_it()
    {
        File.WriteAllText(_app.In("dir/a.txt"), string.Join('\n', Enumerable.Range(1, 500)));
        await _app.OpenAsync("dir", "a.txt");
        _app.Press(PhysicalKey.F3);
        await TestWindow.UntilAsync(() => _app.ViewModel.Page == Page.Viewer);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var canvas = _app.Window.GetVisualDescendants().OfType<TextCanvas>().Single();
        Assert.Equal("1", canvas.Rows[0].Text);
        _app.Press(PhysicalKey.ArrowDown);
        Assert.Equal("2", canvas.Rows[0].Text);
        _app.Press(PhysicalKey.End);
        Assert.Equal("500", canvas.Rows[^1].Text);
        _app.Press(PhysicalKey.ArrowDown);
        Assert.Equal("500", canvas.Rows[^1].Text);
        _app.Press(PhysicalKey.Digit2);
        Assert.StartsWith("00000000  31 0A", canvas.Rows[0].Text, StringComparison.Ordinal);

        _app.Press(PhysicalKey.Escape);
        Assert.Equal(Page.None, _app.ViewModel.Page);
        Assert.Null(_app.ViewModel.Viewer.Content);
        Assert.IsType<FileList>(_app.Window.FocusManager!.GetFocusedElement());
    }

    [AvaloniaFact]
    public async Task F4_starts_the_chosen_editor_and_says_when_it_cannot()
    {
        await _app.OpenAsync("dir", "a.txt");
        _app.ViewModel.Editor = "no-such-editor -x";
        _app.Press(PhysicalKey.F4);
        await TestWindow.UntilAsync(() => _app.ViewModel.Status?.Contains("'no-such-editor' could not be started", StringComparison.Ordinal) == true);

        _app.Press(PhysicalKey.F4, RawInputModifiers.Shift);
        _app.Dialog.Input = "a.txt";
        _app.Dialog.ChooseDefault();
        Assert.Equal("This name is taken.", _app.Dialog.Problem);
        _app.Dialog.Input = "b.txt";
        _app.Dialog.ChooseDefault();
        await TestWindow.UntilAsync(() => View.Current?.Name == "b.txt");
        Assert.Equal(0, new FileInfo(_app.In("dir/b.txt")).Length);
    }

    [AvaloniaFact]
    public async Task Space_marks_a_folder_and_shows_its_size()
    {
        File.WriteAllBytes(_app.In("dir/big"), new byte[5000]);
        var expected = Directory.GetFiles(_app.In("dir"), "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
        await _app.OpenAsync("", "dir");
        _app.Press(PhysicalKey.Space);
        Assert.Equal(1, View.MarkedCount);
        await TestWindow.UntilAsync(() => View.Current?.Size == expected);
        Assert.False(View.IsMeasuring(View.Current!));
    }

    [AvaloniaFact]
    public async Task The_command_line_runs_in_the_active_folder()
    {
        await _app.OpenAsync("dir", "a.txt");
        var line = _app.ViewModel.CommandLine;
        _app.Press(PhysicalKey.Enter, RawInputModifiers.Control);
        Assert.Equal("a.txt ", line.Input);
        line.Input = "echo hello> made.txt& echo done";
        _app.Press(PhysicalKey.Enter);
        await TestWindow.UntilAsync(() => !line.IsRunning && line.Output.Contains("\ndone", StringComparison.Ordinal));
        await TestWindow.UntilAsync(() => File.Exists(_app.In("dir/made.txt")));
        Assert.True(line.OutputOpen);

        line.Input = "cd ..";
        _app.Press(PhysicalKey.Enter);
        await TestWindow.UntilAsync(() => _app.ViewModel.Workspace.Active.Current.Folder.Path == _app.In("").TrimEnd('/', '\\'));
        _app.Press(PhysicalKey.ArrowUp);
        _app.Press(PhysicalKey.ArrowUp);
        Assert.StartsWith("echo hello", line.Input, StringComparison.Ordinal);
        _app.Press(PhysicalKey.Escape);
        Assert.False(line.OutputOpen);
        Assert.IsType<FileList>(_app.Window.FocusManager!.GetFocusedElement());
    }

    [AvaloniaTheory]
    [InlineData("a-b_1.txt", "a-b_1.txt", "a-b_1.txt")]
    [InlineData("it's me", "'it'\\''s me'", "\"it's me\"")]
    [InlineData("-rf", "'./-rf'", "\"-rf\"")]
    public void Names_are_quoted_for_the_shell(string name, string unix, string windows) =>
        Assert.Equal(OperatingSystem.IsWindows() ? windows : unix, CommandLineViewModel.Quote(name));

    [AvaloniaFact]
    public async Task Paths_from_the_command_line_open_in_tabs()
    {
        await _app.ViewModel.OpenPathsAsync([_app.In("nope"), _app.In("dir"), _app.In("dir/a.txt")]);
        Assert.Contains("does not exist", _app.ViewModel.Status, StringComparison.Ordinal);
        Assert.Equal([_app.Folder, _app.In("dir"), _app.In("dir")], _app.ViewModel.Workspace.Active.Tabs.Select(t => t.Folder.Path));
        Assert.Equal("a.txt", View.Current!.Name);
    }

    [AvaloniaFact]
    public async Task The_palette_finds_a_command_runs_it_and_remembers_it()
    {
        await _app.OpenAsync("dir", "a.txt");
        _app.Press(PhysicalKey.F1);
        Assert.True(_app.ViewModel.PaletteOpen);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        _app.Window.KeyTextInput("hidden");
        Assert.Equal("view.hidden", _app.ViewModel.Palette.Rows[0].Command.Id);
        Assert.Equal(["Ctrl+H"], _app.ViewModel.Palette.Rows[0].Keys);
        var hidden = _app.ViewModel.Workspace.ShowHidden;
        _app.Press(PhysicalKey.Enter);
        Assert.False(_app.ViewModel.PaletteOpen);
        Assert.NotEqual(hidden, _app.ViewModel.Workspace.ShowHidden);
        Assert.IsType<FileList>(_app.Window.FocusManager!.GetFocusedElement());

        _app.Press(PhysicalKey.P, RawInputModifiers.Control | RawInputModifiers.Shift);
        Assert.Equal(("view.hidden", "Recently used"), (_app.ViewModel.Palette.Rows[0].Command.Id, _app.ViewModel.Palette.Rows[0].Group));
        _app.Press(PhysicalKey.Escape);
        Assert.False(_app.ViewModel.PaletteOpen);
        Assert.Equal(["view.hidden"], _app.Settings.RecentCommands);
    }

    [AvaloniaFact]
    public async Task Closing_asks_while_files_are_worked_on()
    {
        Directory.CreateDirectory(_app.In("to"));
        File.WriteAllText(_app.In("to/a.txt"), "old");
        await _app.OpenAsync("dir", "a.txt");
        _app.Press(PhysicalKey.F5);
        _app.Dialog.Input = _app.In("to") + "/";
        _app.Dialog.ChooseDefault();
        await TestWindow.UntilAsync(() => _app.ViewModel.Dialogs.Current is { HasInput: false });

        _app.Window.Close();
        Assert.True(_app.Window.IsVisible);
        Assert.Equal("Files are still being worked on", _app.Dialog.Title);
        _app.Dialog.ChooseDefault();
        await TestWindow.UntilAsync(() => !_app.Window.IsVisible);
        Assert.Equal("old", File.ReadAllText(_app.In("to/a.txt")));
    }

    public void Dispose() => _app.Dispose();
}
