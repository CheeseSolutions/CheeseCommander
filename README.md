<div align="center">
  <img src="packaging/icon/icon.svg" width="128" alt="CheeseCommander icon">

  # CheeseCommander

  **A free, keyboard-first file manager with split panes and tabs, for Linux, Windows and macOS.**

  <!-- cheese:badges -->
  [![CI](https://img.shields.io/github/actions/workflow/status/CheeseSolutions/CheeseCommander/ci.yml?branch=main&label=CI)](https://github.com/CheeseSolutions/CheeseCommander/actions/workflows/ci.yml)
  [![Latest release](https://img.shields.io/github/v/release/CheeseSolutions/CheeseCommander?label=release)](https://github.com/CheeseSolutions/CheeseCommander/releases/latest)
  [![Nightly](https://img.shields.io/github/v/release/CheeseSolutions/CheeseCommander?include_prereleases&label=nightly)](https://github.com/CheeseSolutions/CheeseCommander/releases)
  [![License: GPL-3.0-or-later](https://img.shields.io/badge/license-GPL--3.0--or--later-blue)](LICENSE)
  ![Platforms: Linux | Windows | macOS](https://img.shields.io/badge/platforms-Linux%20%7C%20Windows%20%7C%20macOS-lightgrey)
  <!-- /cheese:badges -->
</div>

CheeseCommander is for people who miss Total Commander on their other computers. It keeps the two panes, the function
keys and the speed, adds tabs and as many panes as you like, and is the same app on all three systems.

## Features
- **Panes and tabs:** split any pane to the right or down, drag tabs between panes or out to a new one. The layout comes
  back on the next start.
- **The keys you know:** F3 view, F4 edit, F5 copy, F6 move, F7 new folder, F8 trash, Insert and Space to mark, Num + to
  mark by name. Typing jumps to a name.
- **Command palette** (F1): find any command by a part of its name, run it, and see its keys. Every shortcut can
  be changed (Ctrl+K).
- **Copying you can trust:** operations run in the background with progress, pause and cancel. Conflicts ask first, and
  a copy that is cut off leaves no half file behind.
- **Archives as folders:** Enter opens zip, tar, tar.gz and tar.zst files, also inside each other. View files in them, search
  them, and copy or drag out what you need. Alt+F5 packs files into a new one.
- **Open with** any installed app (Ctrl+Shift+Enter), or in its default app with Enter.
- **Properties and permissions** (Alt+Enter), also for many files at once and for everything in a folder.
- **As administrator:** on Linux, when you may not copy, move or delete something, the app offers to do it with the
  administrator's password. On Windows it can restart as administrator.
- **Search** by name and by the text in files (Ctrl+F), and a quick filter for the current folder (Ctrl+S).
- **Viewer** for text, hex and images. A file of many gigabytes opens as fast as a small one.
- **Command line** in the current folder (Ctrl+E), or a terminal there (F9).
- **Clipboard and dragging** to and from other apps, folder sizes, drives and bookmarks.
- Light, dark and high-contrast themes, and in-app updates.

## Screenshots
| Dark | Light |
|---|---|
| ![Two panes side by side, with tabs and marked files](docs/screenshots/main-dark.png) | ![The same window in the light theme](docs/screenshots/main-light.png) |
| ![Search results for a text in Markdown files](docs/screenshots/search-dark.png) | ![Three panes](docs/screenshots/panes-light.png) |

## Install
<!-- cheese:install -->
**[Download the latest release](https://github.com/CheeseSolutions/CheeseCommander/releases/latest)**

| OS | Recommended | Also available |
|---|---|---|
| Windows | Setup.exe (per user, no admin) | Portable zip. winget: not yet |
| macOS | .dmg | .pkg, zip. Homebrew: not yet |
| Linux | [Flatpak](https://cheesesolutions.github.io/flatpak/io.github.CheeseSolutions.CheeseCommander.flatpakref) (`io.github.CheeseSolutions.CheeseCommander`) or AppImage | [apt/dnf repo](https://cheesesolutions.github.io/packages/) (`cheesecommander`), .deb, .rpm, tar.gz. AUR: not yet |

Nightly builds: the pre-releases on the [releases page](https://github.com/CheeseSolutions/CheeseCommander/releases); a nightly install updates to newer nightlies.
<!-- /cheese:install -->

## Updating
In-app updates for Setup.exe, portable, AppImage and macOS installs; package-manager installs show a notice and update
through the package manager. Nightly builds: install one from the releases page; it updates to newer nightlies (the
"Nightly builds" setting).

## Development
Prerequisites: the .NET 11 SDK (`global.json`: 11.0.100 or a later feature band) on Linux, Windows or macOS.
Packaging on Linux also needs `squashfs-tools` (AppImage) and nfpm or podman/docker (.deb, .rpm).

```sh
dotnet build
dotnet test
dotnet run --project src/CheeseCommander.App
dotnet tool restore                                # once: the cheese tool and vpk
dotnet cheese publish -r linux-x64                 # Native AOT publish + the size budget in cheese.json
dotnet cheese package -r linux-x64 --version 0.1.0 # every package format of the RID, on its own OS
```

## Contributing
PRs welcome. Sign off commits (`git commit -s`, DCO) and add a changelog fragment (`changes/unreleased/`). See
[CONTRIBUTING.md](CONTRIBUTING.md).

## License
<!-- cheese:footer -->
[GPL-3.0-or-later](LICENSE). Part of the [CheeseHub](https://github.com/CheeseSolutions/CheeseHub) suite.
<!-- /cheese:footer -->
