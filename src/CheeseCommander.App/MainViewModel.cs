using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Avalonia.Threading;
using CheeseCommander.App.Commands;
using CheeseCommander.App.Controls;
using CheeseCommander.App.Dialogs;
using CheeseCommander.App.Operations;
using CheeseCommander.App.Palette;
using CheeseCommander.App.Search;
using CheeseCommander.App.Shortcuts;
using CheeseCommander.App.Terminal;
using CheeseCommander.App.Viewing;
using CheeseCommander.Core.Archives;
using CheeseCommander.Core.Commands;
using CheeseCommander.Core.Files;
using CheeseCommander.Core.Listing;
using CheeseCommander.Core.Native;
using CheeseCommander.Core.Operations;
using CheeseCommander.Core.Programs;
using CheeseCommander.Core.Search;
using CheeseCommander.Core.Workspaces;
using CheeseSolutions.Avalonia;
using CheeseSolutions.Avalonia.Updates;
using CheeseSolutions.Platform;

namespace CheeseCommander.App;

/// <summary>The main window's state: the settings panel, the update banner and the app's notices.</summary>
internal sealed class MainViewModel : INotifyPropertyChanged, IUpdateHost, IDisposable
{
    private readonly AppMain _app;
    private readonly CheeseTheme _theme;
    private bool _settingsOpen;
    private string? _status;
    private Page _page;
    private Page _behindViewer;
    private bool _disposed;

    public MainViewModel(AppMain app, CheeseTheme theme)
    {
        _app = app;
        _theme = theme;
        Updates = new UpdateBannerViewModel(AppMain.UpdaterOptions, app.Updates, this);
        MenuEntry = new DesktopEntryViewModel(LauncherEntry, typeof(MainViewModel).Assembly, Notify);
        var files = new ArchiveFileSystem(new LocalFileSystem(), Path.Combine(app.Paths.Cache, "unpacked"));
        Workspace = Workspace.Create(
            files,
            action => Dispatcher.UIThread.Post(action),
            app.Settings.Settings.Layout,
            EntryPath.Local(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
        Workspace.ShowHidden = app.Settings.Settings.ShowHidden;
        Operations = new FileOperations(Dialogs, files);
        Running = new OperationsViewModel(Operations);
        Files = new FileActions(Workspace, files, Operations, Dialogs, Notify);
        Keymap = new Keymap(AppCommands.Create(this), app.Settings.Settings.Shortcuts);
        Keymap.Changed += () =>
        {
            _app.Settings.Settings.Shortcuts = Keymap.Save();
            _app.Settings.Save();
            Raise(nameof(KeyBar));
        };
        Shortcuts = new ShortcutsViewModel(Keymap);
        Search = new SearchViewModel(files);
        Viewer = new ViewerViewModel(files);
        CommandLine = new CommandLineViewModel(Workspace);
        Palette = new PaletteViewModel(Keymap, app.Settings.Settings.RecentCommands, () => app.Settings.Save());
        Places = new PlacesMenu(app.Settings.Settings.Bookmarks, () => app.Settings.Save());
    }

    /// <summary>The path box of the active pane should take the focus.</summary>
    public event Action? PathRequested;

    /// <summary>The places menu of a pane should open.</summary>
    public event Action<Pane>? PlacesRequested;

    /// <summary>The quick filter of the active pane should take the focus.</summary>
    public event Action? FilterRequested;

    /// <summary>The command line should take the focus.</summary>
    public event Action? CommandLineRequested;

    /// <summary>
    /// The AppImage's applications-menu entry (CheeseHub R30): the text is the metainfo's and the desktop file's, through
    /// the SDK's CheeseApp, so it matches the packages.
    /// </summary>
    public static DesktopEntryInfo LauncherEntry { get; } = new(
        CheeseApp.Id, CheeseApp.Id + ".desktop", CheeseApp.Name, CheeseApp.GenericName, CheeseApp.Summary, CheeseApp.Categories, CheeseApp.Keywords);

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Title { get; } = CheeseApp.Name;

    /// <summary>The panes and their tabs.</summary>
    public Workspace Workspace { get; }

    /// <summary>The questions on the screen.</summary>
    public DialogQueue Dialogs { get; } = new();

    public FileOperations Operations { get; }

    /// <summary>The operations as the window shows them.</summary>
    public OperationsViewModel Running { get; }

    /// <summary>Copy, move, delete and so on, for the active pane.</summary>
    public FileActions Files { get; }

    /// <summary>All commands with their keys.</summary>
    public Keymap Keymap { get; }

    public ShortcutsViewModel Shortcuts { get; }

    public PaletteViewModel Palette { get; }

    /// <summary>The palette is over the window.</summary>
    public bool PaletteOpen
    {
        get;
        private set => Set(ref field, value);
    }

    public SearchViewModel Search { get; }

    public ViewerViewModel Viewer { get; }

    public CommandLineViewModel CommandLine { get; }

    /// <summary>Drives and bookmarks.</summary>
    public PlacesMenu Places { get; }

    /// <summary>The buttons at the bottom of the window.</summary>
    public IReadOnlyList<KeyBarItem> KeyBar =>
        [.. AppCommands.Bar.Select(id => Keymap.Commands.Single(c => c.Id == id)).Select(c => new KeyBarItem(c.Name, () => Run(c), Keymap.KeysOf(c) is [var key, ..] ? key.ToString() : null))];

    public string VersionText { get; } = $"{CheeseApp.Name} {CheeseApp.Version}";

    /// <summary>The update banner, What's new and the update settings (CheeseSolutions.Avalonia).</summary>
    public UpdateBannerViewModel Updates { get; }

    /// <summary>"Add to applications menu" for an AppImage (CheeseSolutions.Avalonia); the settings panel offers it.</summary>
    public DesktopEntryViewModel MenuEntry { get; }

    /// <summary>On start: an AppImage that is not in the applications menu says so once.</summary>
    public void CheckMenuEntry()
    {
        if (!MenuEntry.Check() || _app.Settings.Settings.DesktopEntryHinted) return;
        _app.Settings.Settings.DesktopEntryHinted = true;
        _app.Settings.Save();
        Notify(MenuEntry.Prompt + " See Settings.");
    }

    public IReadOnlyList<string> ThemeChoices { get; } = CheeseTheme.Choices;

    public string SelectedTheme
    {
        get => _theme.Choice;
        set
        {
            if (value == _theme.Choice) return;
            _theme.Select(value);
            _app.Settings.Settings.Theme = _theme.Choice;
            _app.Settings.Save();
            Raise();
        }
    }

    public bool SettingsOpen
    {
        get => _settingsOpen;
        set => Set(ref _settingsOpen, value);
    }

    /// <summary>What is shown in place of the panes.</summary>
    public Page Page
    {
        get => _page;
        set
        {
            if (value != Page.Shortcuts) Shortcuts.Stop();
            if (value != Page.Viewer) Viewer.Close();
            Set(ref _page, value);
        }
    }

    /// <summary>A short notice in the status bar: what an operation did, the updater's messages.</summary>
    public string? Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    /// <summary>Opens a file in its default app; the window sets it (its launcher).</summary>
    public Func<string, Task<bool>>? OpenFile { get; set; }

    /// <summary>Goes into a folder, or opens a file.</summary>
    public async Task OpenEntryAsync(Pane pane, FileEntry entry)
    {
        var browser = pane.Current.Browser;
        if (browser.Folder is not { } folder) return;
        if (entry == FolderView.Up)
        {
            await browser.UpAsync();
        }
        else if (entry.IsFolder)
        {
            await browser.OpenAsync(folder.Child(entry.Name));
        }
        else if (!entry.IsBroken && ArchiveKinds.IsArchive(entry.Name))
        {
            await OpenArchiveAsync(browser, folder.Child(entry.Name));
        }
        else if (folder.Container is not null)
        {
            // Other apps cannot read it there.
            if (!entry.IsBroken) await ViewAsync(folder.Child(entry.Name));
        }
        else if (Programs.Runs(folder.Child(entry.Name), entry))
        {
            try
            {
                new ProgramCall(folder.Child(entry.Name).Path, []).Start(folder.Path);
            }
            catch (IOException e)
            {
                Notify(e.Message);
            }
        }
        else if (OpenFile is { } open && !await open(folder.Child(entry.Name).Path))
        {
            Notify($"'{entry.Name}' could not be opened.");
        }
    }

    /// <summary>Shows what is in an archive. A large one that is compressed as a whole takes a while, and says so.</summary>
    private async Task OpenArchiveAsync(FolderBrowser browser, EntryPath archive)
    {
        var reading = $"Reading '{archive.Name}'…";
        var opening = browser.OpenAsync(EntryPath.RootOf(archive));
        try
        {
            await opening.WaitAsync(TimeSpan.FromMilliseconds(500));
        }
        catch (TimeoutException)
        {
            Notify(reading);
            await opening;
        }
        if (Status == reading) Status = null;
    }

    /// <summary>
    /// Opens folders given on the command line, each in a new tab of the active pane. A file leads to its folder; what
    /// does not exist is left out, with a notice.
    /// </summary>
    public async Task OpenPathsAsync(IEnumerable<string> paths)
    {
        foreach (var text in paths)
        {
            var isFolder = Directory.Exists(text);
            if (!isFolder && !File.Exists(text))
            {
                Notify($"'{text}' does not exist.");
                continue;
            }
            var path = EntryPath.Local(text);
            var tab = Workspace.AddTab(Workspace.Active);
            await (isFolder ? tab.Browser.OpenAsync(path) : tab.Browser.OpenAsync(path.Parent!, path.Name));
        }
    }

    public void RequestPath() => PathRequested?.Invoke();

    public void RequestPlaces(Pane pane)
    {
        Workspace.Activate(pane);
        PlacesRequested?.Invoke(pane);
    }

    public void RequestFilter() => FilterRequested?.Invoke();

    /// <summary>Runs a command from a menu or the key bar. It works on the panes, so they come back first.</summary>
    public void Run(Command command)
    {
        Page = Page.None;
        command.Run();
    }

    public void OpenShortcuts() => Page = Page.Shortcuts;

    public void OpenPalette()
    {
        Palette.Reset();
        PaletteOpen = true;
    }

    /// <summary>Closes the palette, and runs what was chosen in it on what was there before: a page stays open.</summary>
    public void ClosePalette(Command? chosen)
    {
        PaletteOpen = false;
        chosen?.Run();
    }

    public void OpenSearch()
    {
        Search.Open(Workspace.Active.Current.Folder, Workspace.ShowHidden);
        Page = Page.Search;
    }

    /// <summary>F3: the file at the cursor.</summary>
    public async Task ViewCurrentAsync()
    {
        if (CurrentFile() is { } file) await ViewAsync(file);
    }

    /// <summary>Shows a file over the page that is open now.</summary>
    public async Task ViewAsync(EntryPath file)
    {
        try
        {
            await Viewer.OpenAsync(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Notify($"'{file.Name}' could not be read: {e.Message}");
            return;
        }
        if (Page != Page.Viewer) _behindViewer = Page;
        Page = Page.Viewer;
    }

    /// <summary>The page on the screen is done with: back to what was there before.</summary>
    public void ClosePage() => Page = Page == Page.Viewer ? _behindViewer : Page.None;

    /// <summary>F4: the file at the cursor.</summary>
    public async Task EditCurrentAsync()
    {
        if (Workspace.Active.Current.Folder.Container is not null)
        {
            Notify("Files in archives can be viewed (F3), not edited. Copy it out first (F5).");
            return;
        }
        if (CurrentFile() is { } file) await EditAsync(file);
    }

    /// <summary>Opens a file in the user's editor, or in what the system takes for one.</summary>
    public async Task EditAsync(EntryPath file)
    {
        var editor = ProgramCall.Parse(Editor)
            ?? (OperatingSystem.IsWindows() ? new ProgramCall("notepad.exe", [])
                : OperatingSystem.IsMacOS() ? new ProgramCall("open", ["-t"])
                : null);
        try
        {
            if (editor is not null)
            {
                editor.Start(file.Parent!.Path, file.Path);
            }
            else if (OpenFile is { } open && !await open(file.Path))
            {
                Notify($"'{file.Name}' could not be opened. An editor can be set in the settings.");
            }
        }
        catch (IOException e)
        {
            Notify(e.Message);
        }
    }

    /// <summary>Asks which app to open the marked files in, or the one at the cursor.</summary>
    public async Task OpenWithAsync()
    {
        if (Workspace.Active.Current.Folder is not { Container: null } folder)
        {
            Notify("Other apps cannot read files in archives. Copy them out first (F5).");
            return;
        }
        string[] files = [.. Workspace.Active.Current.Browser.View.Targets.Select(t => folder.Child(t.Name).Path)];
        if (files.Length == 0)
        {
            Notify("Move to a file first.");
            return;
        }
        if (AppChooser.Exists)
        {
            await Try(() => AppChooser.OpenAsync(files));
            return;
        }

        var (fitting, others) = await DesktopApps.FindAsync(files[0]);
        var name = files.Length == 1 ? $"'{Path.GetFileName(files[0])}'" : $"{files.Length} files";
        Palette.Offer(
            [
                .. fitting.Select(a => Choice(a, "For this kind of file")),
                new Command("other", "By its command", "Another program…", [], () => Watch(OpenWithProgramAsync(folder, files))),
                .. others.Select(a => Choice(a, "Other app")),
            ],
            $"Open {name} with: type a part of the app's name");
        PaletteOpen = true;

        Command Choice(DesktopApp app, string group) => new(app.Name, group, app.Name, [], () => Watch(Try(() =>
        {
            app.Open(folder.Path, files);
            return Task.CompletedTask;
        })));
    }

    private async Task OpenWithProgramAsync(EntryPath folder, string[] files)
    {
        var open = new DialogButton("Open", IsDefault: true, Checks: true);
        var dialog = new Dialog
        {
            Title = "Open with another program",
            Message = "Its name or path, with options if it needs some. The files are added at the end.",
            HasInput = true,
            Check = text => ProgramCall.Parse(text) is null ? "Type the name of a program." : null,
            Buttons = [open, new DialogButton("Cancel")],
        };
        if (await Dialogs.AskAsync(dialog) != open) return;
        await Try(() =>
        {
            ProgramCall.Parse(dialog.Input)!.Start(folder.Path, files);
            return Task.CompletedTask;
        });
    }

    /// <summary>Starts something; when it cannot be, says why.</summary>
    private async Task Try(Func<Task> start)
    {
        try
        {
            await start();
        }
        catch (IOException e)
        {
            Notify(e.Message);
        }
    }

    public void RequestCommandLine() => CommandLineRequested?.Invoke();

    /// <summary>Puts the names of the marked entries, or the one at the cursor, in the command line.</summary>
    public void InsertName()
    {
        foreach (var entry in Workspace.Active.Current.Browser.View.Targets) CommandLine.Insert(entry.Name);
        RequestCommandLine();
    }

    public void OpenTerminal()
    {
        // For a place in an archive, the folder that has the archive.
        var folder = Workspace.Active.Current.Folder.OnDisk;
        if ((ProgramCall.Parse(Terminal) ?? Terminals.Find(folder.Path)) is not { } terminal)
        {
            Notify("No terminal was found. One can be set in the settings.");
            return;
        }
        try
        {
            terminal.Start(folder.Path);
        }
        catch (IOException e)
        {
            Notify(e.Message);
        }
    }

    public string Terminal
    {
        get => _app.Settings.Settings.Terminal;
        set
        {
            if (value == _app.Settings.Settings.Terminal) return;
            _app.Settings.Settings.Terminal = value;
            _app.Settings.Save();
            Raise();
        }
    }

    public string Editor
    {
        get => _app.Settings.Settings.Editor;
        set
        {
            if (value == _app.Settings.Settings.Editor) return;
            _app.Settings.Settings.Editor = value;
            _app.Settings.Save();
            Raise();
        }
    }

    /// <summary>Leaves the search for a hit in its folder.</summary>
    public async Task ShowHitAsync(SearchHit hit)
    {
        Page = Page.None;
        if (hit.Path.Parent is { } folder) await Workspace.Active.Current.Browser.OpenAsync(folder, hit.Path.Name);
    }

    public void ToggleHidden()
    {
        Workspace.ShowHidden = !Workspace.ShowHidden;
        _app.Settings.Settings.ShowHidden = Workspace.ShowHidden;
        _app.Settings.Save();
        Notify(Workspace.ShowHidden ? "Hidden files are shown." : "Hidden files are not shown.");
    }

    /// <summary>Lets a command run on; if it fails in a way it does not expect, the user hears of it.</summary>
    public async void Watch(Task task)
    {
        try
        {
            await task;
        }
#pragma warning disable CA1031 // A bug in one command must not end the app, which may be copying files.
        catch (Exception e)
#pragma warning restore CA1031
        {
            _app.CommandFailed(e);
            Notify($"That did not work: {e.Message}");
        }
    }

    /// <summary>Asks whether to stop the running operations, if there are any.</summary>
    /// <returns>True when nothing is running any more.</returns>
    public async Task<bool> StopOperationsAsync()
    {
        if (Operations.Operations is not { Count: > 0 } running) return true;
        var stop = new DialogButton("Stop and quit", IsDefault: true, IsDanger: true);
        var answer = await Dialogs.AskAsync(new Dialog
        {
            Title = "Files are still being worked on",
            Message = "Quitting stops this. What is already done stays, and no half-copied file is left behind.",
            Buttons = [stop, new DialogButton("Cancel")],
        }, first: true);
        if (answer != stop) return false;
        Operations.Dispose();
        await Task.WhenAll(running.Select(o => o.Finished));
        return true;
    }

    /// <summary>Closes the window; set by it.</summary>
    public Action? CloseWindow { get; set; }

    /// <summary>Windows gives the rights to a whole program: it asks, and this one makes room for the new one.</summary>
    public Task RestartAsAdministratorAsync()
    {
        if (Operations.Operations.Count > 0)
        {
            Notify("Files are still being worked on. Restart when that is done.");
            return Task.CompletedTask;
        }
        // The new one reads where the panes are.
        _app.Settings.Settings.Layout = Workspace.Save();
        _app.Settings.Save();
        try
        {
            using var process = Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" });
        }
        catch (Win32Exception)
        {
            Notify("Windows did not allow it.");
            return Task.CompletedTask;
        }
        CloseWindow?.Invoke();
        return Task.CompletedTask;
    }

    /// <summary>Keeps the layout for the next start.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Search.Dispose();
        Viewer.Dispose();
        CommandLine.Dispose();
        Running.Dispose();
        Operations.Dispose();
        _app.Settings.Settings.Layout = Workspace.Save();
        _app.Settings.Save();
        Workspace.Dispose();
    }

    /// <summary>Opens a web page; the window sets it (its launcher).</summary>
    public Func<string, Task>? OpenUrl { get; set; }

    /// <summary>The file at the active pane's cursor; null, with a notice, when it is not a file.</summary>
    private EntryPath? CurrentFile()
    {
        var browser = Workspace.Active.Current.Browser;
        if (browser.Folder is { } folder && browser.View.Current is { IsFolder: false, IsBroken: false } entry) return folder.Child(entry.Name);
        Notify("Move to a file first.");
        return null;
    }

    public void Notify(string message) => Status = message;

    public Task OpenUrlAsync(string url) => OpenUrl?.Invoke(url) ?? Task.CompletedTask;

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Raise(name);
    }

    private void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
