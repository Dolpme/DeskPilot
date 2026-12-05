# Product Requirements Document — DeskPilot

**Version:** R2 / 1.2.0 requirements
**Implementation:** Avalonia desktop shell with shared local SQLite state. This document describes product requirements; implementation boundaries are documented in [README](../README.md) and [architecture](ARCHITECTURE.md).

**R2 contract:** both modes are production modes with one global category/rule/membership model. Workspaces own layout, category visibility, current view and appearance. First run installs ten versioned default categories/rules, scans only real desktop entries and explicitly mapped directories, and opens Unified Workspace. Grouped FileWorkspace is the default; tabs share data and state. Floating Desktop defaults to one aggregate file window; separate category windows are optional. Editor teardown drains pending edits, including changes made during persistence. See [ADR-0009](adr/ADR-0009-global-file-workspace.md) and [ADR-0011](adr/ADR-0011-shared-presentation.md).

## 1. Product statement

DeskPilot is a local-first Windows desktop workspace that unifies visual file organization and personal task management. It has two first-class presentation modes backed by one shared application model.

### 1.1 Unified Workspace

A single integrated surface based on the user's supplied reference image:

- Header: date/time and optional account-free local status.
- Information area: optional widgets such as weather/news; network-dependent widgets are optional and must fail gracefully.
- Notes area: local sticky notes.
- Calendar/task area: local calendar view and task list.
- File area: folder/document/archive/image/custom categories, search, sort, and grouped entries.
- Dock: user-selected application, folder, file, and URL shortcuts.

### 1.2 Floating Desktop

Independent, freely positioned components inspired by Coodesker:

- File zones and folder portals.
- Todo widget.
- Calendar widget.
- Notes widget.
- App dock/launcher.
- Optional information widgets.

Each component supports position, size, visibility, collapse, locking, opacity and display assignment. New workspaces request desktop-host attachment and lock component positions by default; saved existing layer preferences are preserved. Daily activation restores components without opening management. The tray and widget More menu explicitly open desktop management, including recovery when all components are hidden. The controller offers Fix to Desktop (attach and lock) and Adjust Layout (temporarily float and unlock), with actual attachment counts. Floating titles retain Collapse and More; other window actions remain available in More. Collapsed views preserve editors and display summaries from the actual current view, retaining visible errors. Initial or explicitly rearranged layouts prefer compact screen edges with a slim horizontal Dock; saved manual layouts take precedence. Normal floating layers remain available, including topmost and ordinary bottom placement. Desktop-host attachment must fall back visibly if host/DPI/attachment checks fail. HWND_BOTTOM is never considered embedding. Wallpaper, desktop icon input, Explorer restart, virtual desktops and physical mixed-DPI behavior require Windows runtime evidence; native unit tests alone do not accept them. See [ADR-0010](adr/ADR-0010-desktop-layers.md).

## 2. Confirmed product decisions

| Area | Decision |
|---|---|
| Task data | Fully self-built local task system; no TickTick integration dependency |
| File organization | Visual grouping only; never move/copy/rename/delete original files |
| Product scope | Complete desktop workspace |
| Presentation | Both Unified Workspace and Floating Desktop |
| Visual reference | User-provided warm dark translucent dashboard screenshot |
| UI technology | Avalonia; see [ADR-0004](adr/ADR-0004-ui-framework.md) |
| Data | Local SQLite; offline core behavior |

## 3. User goals

1. Make a crowded Windows desktop understandable at a glance.
2. Categorize existing desktop items without changing their physical locations.
3. Automatically suggest visual categories for newly discovered items.
4. View and manage tasks without opening a separate task application.
5. Switch between one integrated panel and independent desktop components.
6. Keep personal data local and recoverable.

## 4. Functional requirements

### FR-FILE-01: Visual zones

- Create, rename, reorder, hide, show, collapse, and remove zones.
- Assign a path reference to a zone.
- Store per-item visual coordinates and display metadata.
- Support drag/drop between zones as a metadata-only membership change.
- Removing a zone must not delete its referenced files; the product must ask how to reassign or leave references ungrouped.
- Explicit references survive zone removal independently of membership; a selected reassignment is manual and takes priority over rules.

### FR-FILE-02: File presentation

- Show files, folders, shortcuts, and common metadata.
- Open selected items through the Windows default handler.
- Offer context actions for opening original paths and managing visual references.
- Handle missing/unavailable paths without deleting stored references.
- Folder portals browse an existing directory in place; no import or move.

### FR-FILE-03: Classification

Supported rule conditions: extension equals, filename contains, filename wildcard, and entry kind; conditions within a rule use AND. Priority is manual membership, user-defined rules, built-in defaults, then uncategorized fallback. Rules within a family use descending numeric priority. First run enables automatic visual classification, and the user can disable it globally; explicit preview/apply remains available. Changing rules clears computed memberships and preserves manual ones. A file has only one global visual membership regardless of workspace. Default rules are versioned and user edits must survive restart/upgrade.

Creation/modification time and size rule conditions are outside the current scope.

### FR-TASK-01: Local task model

- Inbox and user-defined lists.
- Today, upcoming, completed, and overdue views.
- Title, notes, priority, due date, reminder, tags, subtasks, recurrence.
- Quick add, edit, complete, reopen, search, and history.
- Reopening a recurring occurrence preserves its generated successor and edits; completing it again must not generate a duplicate successor.
- All core task operations work offline.

### FR-TASK-02: Reminders

- Due-time and advance reminders.
- Repeat reminders.
- Snooze/defer.
- Notifications must survive workspace-mode switching.
- Reminder delivery requires the application to run and is subject to Windows notification policy. Sleep/resume and hardware-specific behavior need corresponding runtime validation.

### FR-WORKSPACE-01: Layouts

- Save named layouts.
- Layout mode is Unified or Floating.
- Layout stores widget positions, dimensions, visibility, z-order, and display identity.
- Switching modes must not duplicate or fork task/file data.

### FR-WIDGET-01: Widgets

Initial widget types: FileBrowser, Todo, Calendar, Notes, AppDock. Weather and News are optional later widgets and must not be required for offline operation.

### FR-SETTINGS-01: Appearance

- Light/dark/system theme.
- Warm translucent surfaces with shared semantic colors.
- Configurable opacity and component geometry; shared spacing and corner-radius tokens.

### FR-DATA-01: Local storage

- SQLite database.
- Export/backup and restore.
- Database integrity check.
- Schema migrations.
- No telemetry or upload of desktop contents by default.

## 5. Non-functional requirements

- Local-first and offline-capable for core file/task workflows.
- No destructive file operations.
- Responsive UI with asynchronous file enumeration.
- Recover layout after Explorer restart and display topology changes using platform adapters and geometry constraints.
- Minimize idle CPU and memory use; distinguish short samples from long-running measurements.
- Respect Windows DPI scaling and multi-monitor geometry.
- Gracefully handle missing files, disconnected drives, permissions, and invalid paths.

## 6. Out of scope for initial release

- Cloud synchronization.
- TickTick account/API integration.
- File moving, copying, renaming, or deleting as an automatic organizer feature.
- Full project-management system.
- AI classification or content indexing.
- News/weather as required functionality.
- macOS/Linux support commitment.

## 7. Acceptance principles

A feature is not accepted solely because it renders. It must preserve the safety invariants, persist correctly, behave after restart, and include automated/manual evidence.
