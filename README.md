# DeskPilot

Personal Windows Desktop Workspace — R2 / 1.2.0. Global visual file categories, local tasks, a calendar, sticky notes, and a shortcut dock share one SQLite store across Unified Workspace and Floating Desktop. Core workflows require no account or cloud service.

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

File categories, rules and memberships are global across workspaces. Workspaces control visible categories, grouped/tab views, layout and appearance. First run creates ten categories and versioned default rules, scans only the user/public desktop and explicitly mapped directories, and opens Unified Workspace. Floating Desktop defaults to one aggregate FileWorkspace, with optional advanced category windows. Hiding an advanced window does not hide its aggregate category.

Manual assignments take precedence over user rules, built-in rules and the uncategorized fallback. Supported Windows file IDs allow unique external renames to update references and tags when the old path is confirmed missing; ambiguous identities are preserved without guessing. Changes affect only application metadata.

Pending note and file-view edits are drained before an editor is hidden or replaced, including edits arriving during a write. Geometry flushes wait for in-flight writes. Rule changes invalidate calculated memberships while preserving manual assignments. Custom ordering stores visual slots. Module notifications avoid rebuilding files for note/task/calendar updates. Runtime diagnostics rotate at 1MiB with three retained histories. See [R2 data ADR](docs/adr/ADR-0009-global-file-workspace.md) and [presentation ADR](docs/adr/ADR-0011-shared-presentation.md).

## Boundaries

Floating layers support normal, topmost, ordinary bottom z-order, and an opt-in Explorer desktop-host attachment. Attachment uses SetParent/WS_CHILD and checks host availability and DPI context; unavailable or rejected attachment falls back to a normal floating window with a reason. HWND_BOTTOM is not embedding. Native parent/child tests do not establish compatibility with every Explorer version, virtual desktop, or monitor setup. See [layer ADR and verification limits](docs/adr/ADR-0010-desktop-layers.md).

Reminders require a running application and are subject to Windows policy. Recurrence retains its anchor UTC offset; daylight-saving wall-clock transitions remain a limitation. Physical multi-monitor and mixed-DPI behavior requires hardware verification beyond geometry tests. Installer binaries are unsigned. Self-uninstall may leave a temporary bootstrap copy. Release evidence and outstanding checks are recorded under artifacts/R2 when available; screenshots are not generated from mockups.

## License

DeskPilot's original source code and documentation are licensed under the [MIT License](LICENSE). The UI reference images in `references/R2-UI/` and third-party components are subject to their respective rights and license terms. The publish script generates third-party notices from restored dependencies.
