# Architecture

```
CheeseCommander.App ──► CheeseCommander.Core
```

- **CheeseCommander.Core**: the domain. No UI references; AOT-compatible; this is the app's API.
  - `Files`: `IFileSystem` lists and watches folders and opens files (`LocalFileSystem` is the disk). An `EntryPath` is a
    local path or a path inside a container file, which is how archives are browsed like folders. `EntryOrder` sorts a
    listing; names go by the user's language, with numbers by value. `FolderSize` adds up a folder, `FileKinds` tells a
    file's kind by its extension, `Permissions` changes who may do what (Windows shows its own `PropertySheet`), and `NameMasks` reads masks such as `*.jpg; *.png`.
  - `Archives`: `ArchiveFileSystem` adds the insides of zip, tar, tar.gz and tar.zst files to the local disk, read-only,
    with .NET's own readers. `ArchiveKinds` knows them by name. An archive is open only while a pane, a copy or a stream
    uses it, so it does not keep a disk from being unmounted. A compressed tar has no table of contents: it is unpacked
    once to a private temporary file in the cache folder, which has no name on Linux and macOS (Windows deletes it with
    its handle), so a crash leaves nothing. Names in archives are not trusted: `ArchiveNode` drops `/` and `..`.
    `ArchiveWriter` makes new archives; existing ones are not changed.
  - `Operations`: `FileOperations` runs copies, moves, deletes and packing one after another on its own thread; renames in place
    and the trash do not wait for them. An `OperationRunner` first reads the source tree, then works through it, and
    asks about conflicts and errors through `IOperationPrompts`. Files are written under a temporary name
    (`.*.cheesecommander-part`) and renamed when complete. Copies out of an archive make its links last, so a link
    cannot redirect the archive's own files; `WindowsNames` changes names that Windows would take for something else.
    When the user's rights are not enough, the user can let the rest of the operation work through an `AdminShell` (in
    `Native`, Linux only): one root shell from `pkexec`, for one operation, with one password. The app itself never runs
    as root. It gets quoted absolute paths, and archives are read by the user before the finished file goes to it.
  - `Listing`: `FolderView` is what a file list shows (rows, cursor, marks, order, filter, and folder sizes once asked
    for); `FolderBrowser` walks through folders and keeps the view up to date from the watcher.
  - `Workspaces`: `Workspace` is the window's layout as a tree (`Split`, `Pane` with `FolderTab`s), the active pane and
    the target of copies (the pane used before it). `LayoutState` is its saved form, in the settings.
  - `Commands`: a `Command` is anything the user can do; the `Keymap` says which `Shortcut`s run it, from the defaults
    and the user's changes (only those are saved). A shortcut belongs to one command at most. `CommandSearch` finds
    commands by parts of words, for the palette.
  - `Search`: a `FileSearch` walks the folders below one, by name and by the text in the files. It does not follow
    links.
  - `Viewing`: `FileText` turns the part of a file that is on the screen into rows of text or hex; places are byte
    offsets, so the file's size does not matter.
  - `Programs`: `ProgramCall` is a program with arguments as the user types it, such as the editor; `ShellCommand` runs
    a line in the user's shell and captures its output; `Terminals` finds a terminal app; `Programs` says which files
    Enter runs itself; `DesktopApps` reads the installed apps of a Linux desktop for "Open with", which the palette then
    offers. Windows and macOS ask themselves (`AppChooser` in `Native`).
  - `Places`: `Drives` lists the disks a person would look for, and does not wait for a network drive that is gone.
  - `Native`: the P/Invokes: rename without the silent copy, cloning, `CopyFileEx`, the three systems' trash
    (`ITrash`, which never deletes for good), and `Flatpak`.
- **CheeseCommander.App**: `Program` runs the updater's startup hooks, then `AppMain` composes the app from the CheeseHub
  runtime packages: `AppPaths` (folders), `AppLog` (rolling log), `JsonSettingsStore<Settings>` (settings),
  `UpdateFlow` (updates); then Avalonia starts `App` (CheeseTheme: the suite palette and accent) and `MainWindow`
  (CheeseSolutions.Avalonia window chrome, `WindowPlacement`, update banner and What's new) on `MainViewModel`. Paths
  given on the command line open in tabs.
  - `Controls/FileList` draws the visible rows of a `FolderView` itself: no item containers, so a folder of 100,000
    entries costs as much per frame as a small one. `Controls/EntryIcons` gives each `FileKind` its glyph and colour;
    the OS's icon theme is not used.
  - `Controls/WorkspaceView` turns the layout tree into grids; a `PaneView` is kept as long as its pane lives.
    On Linux a drag of files stays inside the app until it leaves the window (`PaneView.FileDrag.cs`): KWin shows the
    "forbidden" cursor for every drag the system knows of between X11 windows. A drag out of an archive stays inside on
    every system, as other apps cannot read there; it only copies.
  - `Commands/AppCommands` lists all commands. The window's key handler, the menus, the key bar, the palette and the
    shortcuts page all read them from the `Keymap`; a new command is one line there. Keys that belong to the file list
    itself (arrows, Enter, Space, Insert, letters) are handled in `FileList` and cannot be rebound.
  - `Palette` is the command palette (F1) over the window. It gets every key while it is open; what is chosen runs on
    what was there before.
  - A `Page` (shortcuts, search, viewer) takes the place of the panes for a while; its view is an `IPageView`, which
    gets every key of the window. Commands from a menu bring the panes back first. `Shortcuts`, `Search` and `Viewing`
    hold the three pages; the viewer draws its rows itself (`TextCanvas`), like the file list.
  - `Terminal` is the command line at the bottom and its output.
  - `Operations/FileActions` is what the file commands do: ask, enqueue in `FileOperations`, refresh the panes.
  - `Operations/FileTransfer` is files on the clipboard or dragged, with each system's own mark for "cut". Whoever
    takes the files copies or moves them; the side they come from does nothing.
  - `Dialogs/DialogQueue` shows one question at a time inside the window; it also answers the operations'
    `IOperationPrompts` from their thread. The default answer to those never loses data, as they can appear while the
    user types.

## Deviations from the suite
- **The Flatpak is not a sandbox in effect.** A file manager works on all files and starts other programs, so it may reach
  the user's files and run programs on the system (`packaging/flatpak/`). `Native/Flatpak` holds what differs inside:
  - Programs, the editor, the terminal, the command line and files opened with Enter go through `flatpak-spawn --host`. A
    cancelled command is stopped by its process group on the system; killing `flatpak-spawn` would leave it running.
  - The trash is the desktop's, not the one in the app's own `XDG_DATA_HOME`.
  - `/`, `/usr` and `/etc` are the sandbox's own. "File system" in the places menu opens the real ones, below
    `/run/host/root` (Flatpak 1.18 and later; older versions have only `/run/host/usr` and `/run/host/etc`).
  - To run the core tests inside an installed Flatpak: `flatpak run --env=DOTNET_ROOT=<sdk> --command=<sdk>/dotnet
    io.github.CheeseSolutions.CheeseCommander <CheeseCommander.Core.Tests.dll>`.
- **Language data** (the SDK sets `InvariantGlobalization`): file names are sorted the way the user's language does, so
  the app needs ICU. Windows and macOS have it; on Linux the packages depend on `libicu`, and the AppImage needs it
  installed. Text the app writes itself (sizes, dates) stays culture-free.
