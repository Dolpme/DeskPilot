# Feature Spec: Unified and Floating Modes

## Shared state

Both modes share tasks, file references, zones, rules, notes, app shortcuts, and user settings.

## Unified mode

A single panel composed from reusable widgets. The file browser is the primary region. Todo/calendar/notes are supporting regions. Dock anchors the lower edge. Optional information widgets must not block offline core use.

## Floating mode

Independent windows for one aggregate FileWorkspace, Todo, Calendar, Notes and horizontal AppDock. Optional advanced category windows can be added. Each stores position, size, visibility, collapse, locking, opacity, layer and display identity. Normal floating layers and optional checked desktop-host attachment are separate implementations; failed attachment restores normal floating with an explanation.

## Switching modes

Switching mode changes presentation only. It must not clone data, rewrite file paths, reset task state, or create a second copy of widgets' underlying content.

Presentation reconciliation drains note and file-view edits before hiding or destroying a component, including edits arriving during persistence. Geometry is flushed separately and waits for ongoing writes. Category visibility is a workspace view setting; hiding an advanced category window does not hide the aggregate category. Native display and Explorer events recover visible placement and layering; actual Shell and hardware compatibility requires runtime evidence.
