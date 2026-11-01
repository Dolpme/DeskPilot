# Feature Spec: Unified and Floating Modes

## Shared state

Both modes share tasks, file references, zones, rules, notes, app shortcuts, and user settings.

## Unified mode

A single panel composed from reusable widgets. The file browser is the primary region. Todo/calendar/notes are supporting regions. Dock anchors the lower edge. Optional information widgets must not block offline core use.

## Floating mode

Independent windows/panels for file zones, Todo, Calendar, Notes, and AppDock. Each stores position, size, visibility, z-order, and display identity.

## Switching modes

Switching mode changes presentation only. It must not clone data, rewrite file paths, reset task state, or create a second copy of widgets' underlying content.

Presentation reconciliation waits for pending editor content to persist before hiding or destroying a component. Geometry is flushed separately to preserve newly requested placements. Unified file zones respect each associated widget's visibility. Native display and Explorer events recover visible placement and layering.
