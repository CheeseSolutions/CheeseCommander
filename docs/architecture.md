# Architecture

```
CheeseCommander.App ──► CheeseCommander.Core
```

- **CheeseCommander.Core**: the domain. No UI references; AOT-compatible; this is the app's API.
  - `Files`: `IFileSystem` lists and watches folders (`LocalFileSystem` is the disk). An `EntryPath` is a local path or
    a path inside a container file, so archives can be browsed like folders later. `EntryOrder` sorts a listing;
    names compare by `NaturalComparer`, which is culture-free (the app runs without ICU).
- **CheeseCommander.App**: `Program` runs the updater's startup hooks, then `AppMain` composes the app from the CheeseHub
  runtime packages: `AppPaths` (folders), `AppLog` (rolling log), `JsonSettingsStore<Settings>` (settings),
  `UpdateFlow` (updates); then Avalonia starts `App` (CheeseTheme: the suite palette and accent) and `MainWindow`
  (CheeseSolutions.Avalonia window chrome, `WindowPlacement`, update banner and What's new) on `MainViewModel`.

## Deviations from the suite
- **No Flatpak** (CheeseHub R28, SHOULD): its sandbox hides parts of the host's files and stops the app from starting
  other programs directly, which is most of a file manager's work. Linux gets the AppImage, deb, rpm and AUR packages.
