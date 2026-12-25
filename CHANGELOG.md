# Changelog

All notable changes to this project are documented in this file. The format is based on
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to
[Semantic Versioning](https://semver.org/spec/v2.0.0.html). It is generated from `changes/unreleased/` at each
release (`dotnet cheese changes release`).

## [0.4.0] - 2026-12-25

### Added
- Alt+F5 packs files and folders into a new zip, tar, tar.gz or tar.zst archive
- Archives as folders: Enter opens zip, tar, tar.gz and tar.zst files. View and search the files in them, and copy them out with F5
- Drag files out of an archive to another pane to copy them there
- Open with (Ctrl+Shift+Enter): choose the app that opens the marked files
- Properties and permissions (Alt+Enter), for one or many files and everything in a folder
- Work as administrator: on Linux, copy, move, rename, delete, make folders and change permissions with the administrator's password where your own rights are not enough; on Windows, restart the app as administrator

## [0.3.0] - 2026-12-22

### Added
- Click a folder in the path above a list to go there; double-click the path, or click beside it, to edit it as text.
- The mouse's back and forward buttons go through the folders you visited, in the pane under the pointer.

### Fixed
- Dragging files between panes on Linux shows the copy or move cursor instead of the forbidden one.

## [0.2.0] - 2026-12-22

### Added
- A Flatpak for Linux. Programs, the editor, the terminal and the command line run on your system, and the trash is your desktop's

## [0.1.0] - 2026-12-22

### Added
- **Panes and tabs**: split the window to the right or down into as many panes as you like, each with its own tabs. Drag a tab to another pane, or to the edge of one to split it. The layout comes back on the next start.
- **A fast file list** for the keyboard: type to jump to a name, mark files with Insert or by name, filter the folder (Ctrl+S), and sort by name, extension, date or size. Names sort the way your language does, and every kind of file has its icon and colour.
- **Copy, move, rename and delete** with F5 to F8. Operations run in the background with progress, pause and cancel, ask when a file already exists, and leave no half-written file behind. F8 moves to the trash.
- **Clipboard and dragging**: copy, cut and paste files with other file managers, and drag them between panes and other apps.
- **Search** for files by name and by the text in them (Ctrl+F).
- **Viewer** (F3) for text, hex and images; a file of many gigabytes opens as fast as a small one. F4 opens the file in your editor.
- **Drives and bookmarks** in a menu of each pane (Ctrl+D).
- **Folder sizes**: Space shows the size of a folder, Alt+Shift+Enter the sizes of all folders in the list.
- **Command line** in the current folder (Ctrl+E), or a terminal there (F9). Enter on a program or script runs it.
- **Command palette** (F1): find any command by a part of its name, run it, and see its keys. Every shortcut can be changed (Ctrl+K).
- **From a terminal**: `cheesecommander` opens the folders you give it in tabs.
- **Light, dark and high-contrast themes**, and updates from inside the app. Installs from a package manager are updated by it.
