# ADR-0008: Persist editors before teardown and invalidate derived file state

Status: Accepted (R1, 2026-11-01)

## Context

Unified Workspace and Floating Desktop share persistent content, but their windows can be hidden or replaced independently. Debounced note writes could outlive their editor. Rule-derived memberships could survive changes to the ordered rule set. Reapplying native window layers every 500ms also caused unnecessary work.

## Decision

- Serialize presentation reconciliation. Drain pending note writes before hiding or destroying editors, including edits made while a previous write is in flight. A failed save prevents teardown and is reported.
- Flush content separately from geometry. Reconciliation must preserve newly requested visibility and placement rather than writing stale window state over them.
- Treat `ClassificationRule` memberships as derived cache. Saving or deleting any rule invalidates computed memberships for the ordered rule set; `Manual` memberships survive. Catalog refresh recomputes enabled automatic classification. Explicit reclassification removes stale computed memberships for evaluated files in the current workspace.
- Store custom file order as manual membership slots (`X` index, `Y = 0`) with zone sort `custom`. This is ordered layout, not arbitrary pixel positioning. Original files are never changed.
- Respect both zone and widget visibility in unified file views. Recover unified and floating geometry on display changes.
- Reapply desktop layers on foreground, minimize-end, desktop-switch, display and Explorer recovery events. Keep the 500ms runtime timer only for instance activation/exit requests; reminders and catalog refresh have separate longer cadences.
- Rotate runtime diagnostics at 1MiB, retaining three histories and bounding individual entries. Logging failures do not terminate the application.
- Clean owned install staging on failure; commit receipts after payload replacement. Rollback failure retains recovery files. Remove shell shortcuts only after checking their target and remove registry registration only when owned by the installation.

## Alternatives and consequences

Per-rule membership provenance would allow narrower invalidation but requires a schema change and conflict policy. Whole-cache invalidation is deterministic with the existing schema; automatic classification may briefly show ungrouped files until refresh. Manual assignments remain authoritative.

Flushing geometry on every state notification was rejected after regression testing showed it overwrote a newly requested placement. Content-only barriers preserve both persistence and command intent.

Public Win32 z-order remains the supported desktop-layer fallback; no private Explorer parenting is added. Event-driven recovery does not establish physical mixed-DPI correctness without hardware tests.

## Evidence

Regression tests in WorkbenchContentTests, ModeLifecycleTests, RuntimeProcessTests, InstallerTests and WindowIntegrationTests cover stale classifications, manual precedence, editor teardown/in-flight edits, visibility, disconnected geometry, bounded logs, failed installs, rollback, shortcut ownership and native focus/layer behavior. R1 delivery reports contain actual run logs and separate native-message tests from a real Explorer restart. Short resource samples do not establish multi-day stability.
