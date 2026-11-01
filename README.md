# DeskPilot

Personal Windows Desktop Workspace. Visual file zones, local tasks, a calendar, sticky notes, and a shortcut dock share one SQLite store across Unified Workspace and Floating Desktop. Core workflows require no account or cloud service.

[简体中文](README.zh-CN.md) · [User guide](docs/USER-GUIDE.md)

## File safety

Zones store references to original paths. Dragging, classification, removing mappings, and deleting zones never move, copy, rename, or delete original files. Folder portals read the original directory in place.

## Build and test

Use Windows x64, PowerShell 7, and the .NET 10 SDK selected by `global.json`. NuGet access is required for dependency restore. Production UI uses Avalonia 11.3.22; package versions and lock files are included.

```powershell
pwsh -NoProfile -File scripts/verify-project.ps1
pwsh -NoProfile -File scripts/build-test.ps1
pwsh -NoProfile -File scripts/publish.ps1 -NoRestore
```

The build script restores dependencies, builds Release, and runs all four test projects. Logs and test results go under `artifacts/`. Publishing produces a self-contained application in `artifacts/staging/release/` and `artifacts/staging/installer/DeskPilot-Setup.exe`. Use the publish script so the installer embeds the application payload and third-party notices.

```powershell
pwsh -NoProfile -File scripts/test-desktop.ps1
pwsh -NoProfile -File scripts/test-installer.ps1
```

These integration scripts launch real Windows processes in isolated test directories. The installer test installs, upgrades, and uninstalls an isolated copy with shell registration disabled.

## Run

Install using `DeskPilot-Setup.exe`, or run the published `DeskPilot.exe`. Published output includes the .NET runtime. Data defaults to `%LOCALAPPDATA%\DeskPilot`; uninstall preserves personal data.

- Switch workspaces, themes, and modes from the header.
- Move floating widgets by their headers and resize using the lower-right handle.
- `Ctrl+Alt+Space`: show DeskPilot; `Ctrl+N`: new task; `F5`: refresh.
- Closing a panel hides it to the tray. Choose Exit to save and stop background execution.
- `--data-dir <directory>` isolates data, `--background` starts in the background, and `--exit` requests a clean exit for that data directory.

## Project structure

| Directory | Responsibility |
|---|---|
| `src/DeskPilot.Core` | Domain entities, invariants, classification, recurrence, display geometry |
| `src/DeskPilot.Application` | Use cases, shared state, tasks, reminders, files, notes, dock, configuration |
| `src/DeskPilot.Infrastructure` | SQLite, serialization, migrations, backup and recovery |
| `src/DeskPilot.Windows` | Shell, icons, tray, global hotkeys, startup, window layering |
| `src/DeskPilot.Desktop` | Avalonia composition root, shared widgets, themes, lifecycle |
| `src/DeskPilot.Installer` | Per-user installation, upgrade rollback, shortcuts, uninstall |
| `tests/` | Domain, persistence, Windows, headless UI and runtime tests |
| `scripts/` | Structure verification, build, publish and process integration tools |
| `docs/` | Product requirements, architecture, data model, design system and ADRs |

See [architecture](docs/ARCHITECTURE.md), [data model](docs/DATA-MODEL.md), [design system](docs/UI-DESIGN-SYSTEM.md), and [framework ADR](docs/adr/ADR-0004-ui-framework.md).

## Reliability and layout

Pending note edits are persisted before an editor is hidden or replaced. Rule changes invalidate calculated memberships while preserving manual assignments. Unified file views respect each zone's component visibility. Select a zone and the custom sort option, then drag one tile before another to save its order. Window recovery uses display/Explorer events; desktop layering responds to native window events. Runtime diagnostics rotate at 1MiB with three retained histories. See [lifecycle ADR](docs/adr/ADR-0008-lifecycle-and-derived-state.md).

## Boundaries

Desktop layering uses public Win32 z-order APIs; it does not embed widgets between wallpaper and desktop icons. Reminders require a running application and are subject to Windows policy. Recurrence retains its anchor UTC offset; daylight-saving wall-clock transitions remain a limitation. Physical multi-monitor and mixed-DPI behavior requires hardware verification beyond geometry tests. Installer binaries are unsigned. Self-uninstall may leave a temporary bootstrap copy.

No license for DeskPilot's own source has been selected; this repository does not grant an open-source license. Publishing generates third-party notices from restored dependencies.
