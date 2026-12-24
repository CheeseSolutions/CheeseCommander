using CheeseCommander.Core.Commands;
using CheeseCommander.Core.Files;
using CheeseCommander.Core.Listing;

namespace CheeseCommander.App.Commands;

/// <summary>Everything the app can do, with Total Commander's keys where it has some.</summary>
internal static class AppCommands
{
    public const string View = "file.view";
    public const string Edit = "file.edit";
    public const string Copy = "file.copy";
    public const string Move = "file.move";
    public const string Rename = "file.rename";
    public const string NewFolder = "file.newFolder";
    public const string Trash = "file.trash";
    public const string Delete = "file.delete";

    /// <summary>The buttons at the bottom of the window.</summary>
    public static IReadOnlyList<string> Bar { get; } = [View, Edit, Copy, Move, NewFolder, Trash];

    public static IReadOnlyList<Command> Create(MainViewModel app)
    {
        var workspace = app.Workspace;
        var files = app.Files;
        Command[] windows = !OperatingSystem.IsWindows() || Environment.IsPrivilegedProcess ? []
            : [Everywhere("app.administrator", "App", "Restart as administrator", () => Do(app.RestartAsAdministratorAsync()))];
        return
        [
            Make(View, "Files", "View", () => Do(app.ViewCurrentAsync()), "F3"),
            Make(Edit, "Files", "Edit", () => Do(app.EditCurrentAsync()), "F4"),
            Make("file.openWith", "Files", "Open with…", () => Do(app.OpenWithAsync()), "Ctrl+Shift+Enter"),
            Make(Copy, "Files", "Copy", () => Do(files.CopyAsync()), "F5"),
            Make(Move, "Files", "Move", () => Do(files.MoveAsync()), "F6"),
            Make("file.pack", "Files", "Pack into an archive", () => Do(files.PackAsync()), "Alt+F5"),
            Make(Rename, "Files", "Rename", () => Do(files.RenameAsync()), "Shift+F6"),
            Make(NewFolder, "Files", "New folder", () => Do(files.NewFolderAsync()), "F7"),
            Make("file.newFile", "Files", "New text file", () => Do(files.NewFileAsync(app.EditAsync)), "Shift+F4"),
            Make(Trash, "Files", "Move to trash", () => Do(files.TrashAsync()), "F8", "Delete"),
            Make(Delete, "Files", "Delete permanently", () => Do(files.DeleteAsync()), "Shift+Delete", "Shift+F8"),

            Make("file.properties", "Files", "Properties and permissions", () => Do(files.PropertiesAsync()), "Alt+Enter"),

            Make("clipboard.copy", "Files", "Copy to clipboard", () => Do(files.ToClipboardAsync(cut: false)), "Ctrl+C", "Ctrl+Insert"),
            Make("clipboard.cut", "Files", "Cut to clipboard", () => Do(files.ToClipboardAsync(cut: true)), "Ctrl+X"),
            Make("clipboard.paste", "Files", "Paste from clipboard", () => Do(files.PasteAsync()), "Ctrl+V", "Shift+Insert"),
            Make("clipboard.path", "Files", "Copy path as text", () => Do(files.CopyPathAsync()), "Ctrl+Shift+C"),

            Make("mark.add", "Mark", "Mark by name", () => Do(files.MarkAsync(mark: true)), "Num +"),
            Make("mark.remove", "Mark", "Unmark by name", () => Do(files.MarkAsync(mark: false)), "Num -"),
            Make("mark.invert", "Mark", "Invert the marks", () => Rows().InvertFiles(), "Num *"),
            Make("mark.all", "Mark", "Mark all", () => Rows().MarkAll(), "Ctrl+A", "Ctrl+Num +"),
            Make("mark.none", "Mark", "Unmark all", () => Rows().ClearMarks(), "Ctrl+Num -"),

            Make("go.up", "Go", "Folder above", () => Do(Browser().UpAsync()), "Backspace", "Ctrl+PageUp"),
            Everywhere("go.back", "Go", "Back", () => Do(Browser().BackAsync()), "Alt+Left"),
            Everywhere("go.forward", "Go", "Forward", () => Do(Browser().ForwardAsync()), "Alt+Right"),
            Everywhere("go.placesFirst", "Go", "Drives and bookmarks, first pane", () => app.RequestPlaces(workspace.Panes.First()), "Alt+F1"),
            Everywhere("go.placesLast", "Go", "Drives and bookmarks, last pane", () => app.RequestPlaces(workspace.Panes.Last()), "Alt+F2"),
            Everywhere("go.places", "Go", "Drives and bookmarks", () => app.RequestPlaces(workspace.Active), "Ctrl+D"),
            Everywhere("go.path", "Go", "Type a path", app.RequestPath, "Ctrl+L"),

            Everywhere("go.search", "Go", "Search for files", app.OpenSearch, "Alt+F7", "Ctrl+F"),
            Everywhere("view.filter", "View", "Quick filter", app.RequestFilter, "Ctrl+S"),
            Everywhere("view.hidden", "View", "Show or hide hidden files", app.ToggleHidden, "Ctrl+H"),
            Make("view.refresh", "View", "Refresh", () => Do(Browser().RefreshAsync()), "Ctrl+R", "F2"),
            Make("view.folderSizes", "View", "Sizes of all folders", () => Do(Browser().MeasureAsync(Rows().Rows)), "Alt+Shift+Enter"),
            Make("view.sortName", "View", "Sort by name", () => Rows().SortBy(SortColumn.Name), "Ctrl+F3"),
            Make("view.sortExtension", "View", "Sort by extension", () => Rows().SortBy(SortColumn.Extension), "Ctrl+F4"),
            Make("view.sortModified", "View", "Sort by date", () => Rows().SortBy(SortColumn.Modified), "Ctrl+F5"),
            Make("view.sortSize", "View", "Sort by size", () => Rows().SortBy(SortColumn.Size), "Ctrl+F6"),

            Everywhere("tab.new", "Panes and tabs", "New tab", () => workspace.AddTab(workspace.Active), "Ctrl+T"),
            Everywhere("tab.close", "Panes and tabs", "Close tab", () => workspace.CloseTab(workspace.Active, workspace.Active.Current), "Ctrl+W"),
            Everywhere("tab.next", "Panes and tabs", "Next tab", () => workspace.Active.Cycle(1), "Ctrl+Tab"),
            Everywhere("tab.previous", "Panes and tabs", "Previous tab", () => workspace.Active.Cycle(-1), "Ctrl+Shift+Tab"),
            Make("pane.next", "Panes and tabs", "Next pane", () => workspace.Cycle(1), "Tab"),
            Make("pane.previous", "Panes and tabs", "Previous pane", () => workspace.Cycle(-1), "Shift+Tab"),
            Everywhere("pane.splitRight", "Panes and tabs", "Split right", () => workspace.Split(workspace.Active, down: false), "Ctrl+Shift+Right"),
            Everywhere("pane.splitDown", "Panes and tabs", "Split down", () => workspace.Split(workspace.Active, down: true), "Ctrl+Shift+Down"),
            Everywhere("pane.close", "Panes and tabs", "Close pane", () => workspace.Close(workspace.Active), "Ctrl+Shift+W"),

            Everywhere("line.focus", "Command line", "Go to the command line", app.RequestCommandLine, "Ctrl+E"),
            Make("line.insert", "Command line", "Put the name in the command line", app.InsertName, "Ctrl+Enter"),
            Everywhere("line.terminal", "Command line", "Open a terminal here", app.OpenTerminal, "F9"),

            Everywhere("app.settings", "App", "Settings", () => app.SettingsOpen = !app.SettingsOpen, "Ctrl+,"),
            Everywhere("app.palette", "App", "All commands", app.OpenPalette, "F1", "Ctrl+Shift+P"),
            Everywhere("app.shortcuts", "App", "Change keyboard shortcuts", app.OpenShortcuts, "Ctrl+K"),
            .. windows,
        ];

        FolderBrowser Browser() => workspace.Active.Current.Browser;
        FolderView Rows() => Browser().View;
        void Do(Task task) => app.Watch(task);
    }

    private static Command Make(string id, string group, string name, Action run, params string[] keys) =>
        new(id, group, name, [.. keys.Select(Shortcut.Parse)], run);

    private static Command Everywhere(string id, string group, string name, Action run, params string[] keys) =>
        Make(id, group, name, run, keys) with { Everywhere = true };
}
