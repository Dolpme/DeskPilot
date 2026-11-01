# Product Requirements Document — DeskPilot

**Version:** 1.0 requirements  
**Implementation:** Avalonia desktop shell with shared local SQLite state. This document describes product requirements; implementation boundaries are documented in [README](../README.md) and [architecture](ARCHITECTURE.md).

**R1 reliability contract:** both modes are production modes. Editor teardown waits for persistence; calculated file memberships are invalidated on rule changes while manual assignments survive. Unified zones respect individual widget visibility. Custom order uses persistent slots. Native events drive layer recovery; logs are bounded. See [ADR-0008](adr/ADR-0008-lifecycle-and-derived-state.md) for implementation decisions and evidence boundaries.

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

Each component supports position, size, visibility, z-order, and display assignment. Desktop layering uses public Win32 z-order; embedding between wallpaper and desktop icons is not provided.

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

### FR-FILE-02: File presentation

- Show files, folders, shortcuts, and common metadata.
- Open selected items through the Windows default handler.
- Offer context actions for opening original paths and managing visual references.
- Handle missing/unavailable paths without deleting stored references.
- Folder portals browse an existing directory in place; no import or move.

### FR-FILE-03: Classification

Initial supported rule conditions: extension equals, filename contains, filename wildcard, and entry kind. Rules are ordered by descending priority. Conditions within one rule use AND semantics. Manual assignments override automatic suggestions. Classification produces a preview and updates only DeskPilot visual-membership data after user confirmation.

Creation/modification time and size rule conditions are outside the current scope.

### FR-TASK-01: Local task model

- Inbox and user-defined lists.
- Today, upcoming, completed, and overdue views.
- Title, notes, priority, due date, reminder, tags, subtasks, recurrence.
- Quick add, edit, complete, reopen, search, and history.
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
