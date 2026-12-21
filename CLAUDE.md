# CheeseCommander

@.claude/suite.md

CheeseCommander is a keyboard-first file manager with split panes and tabs for Linux, Windows and macOS, in the
tradition of Total Commander. Stack: .NET 11, C#, Native AOT, Avalonia with CheeseSolutions.Avalonia
(suite theme, icons, window chrome, update banner).

The suite's rules for working here (git, checks, CI, releases) are in `.claude/suite.md`, imported above; the
`cheesehub` Claude Code plugin (`.claude/settings.json`) brings the suite's skills.

## Commands
```sh
dotnet build
dotnet test
dotnet run --project src/CheeseCommander.App
dotnet tool restore                                  # once: the cheese tool and vpk
dotnet cheese doctor --strict                        # the repo against the CheeseHub standards
dotnet cheese publish -r linux-x64                   # Native AOT publish + the size budget in cheese.json
dotnet cheese package -r linux-x64 --version 0.1.0   # every format of the RID, on its own OS
dotnet cheese changes add --type added --summary "…" # a changelog fragment (or the write-changelog-fragment skill)
```

## Project map
| Project | What |
|---|---|
| `src/CheeseCommander.Core` | The headless domain and the app's API: no UI references, AOT-compatible |
| `src/CheeseCommander.App` | The app: composition (`AppMain`: folders, log, settings, updater), `App` (theme), `MainWindow` + `MainViewModel` |
| `tests/` | One xUnit v3 test project per project with logic (Microsoft.Testing.Platform) |

## Rules
- Dependencies point inward: App → Core, never the reverse.
- Colours come from the theme (`{DynamicResource Accent}`, `Surface`, `Text`, ...; CheeseSolutions.Avalonia), icons from
  `cs:Icons`, never hard-coded. Compiled bindings (`x:DataType`) only: the app is Native AOT.
- Settings, data, cache and logs go through `AppPaths` (`CHEESECOMMANDER_HOME` moves them all); never hard-code a folder.

## Docs
- `docs/`: permanent docs (`architecture.md`). Keep them true.
- `work/`: transient notes (plans, status, hand-overs). Prune when done.
