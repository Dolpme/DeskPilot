# Feature Spec: Visual File Organization

## User promise

DeskPilot makes files easier to find without changing where those files are stored.

## Required behaviors

- Zones are visual containers.
- Entries retain original absolute paths.
- Manual assignment takes precedence over automatic classification.
- Rule evaluation is deterministic: descending priority, then stable name ordering.
- Conditions inside one rule are AND.
- Applying a classification changes only the DeskPilot database.
- Folder portals browse existing folders without importing or moving content.
- Unavailable paths remain visible with an unavailable state.
- Rule changes invalidate computed memberships, retaining manual memberships; refresh recomputes enabled automatic classification.
- Custom order persists manual slot indices without changing original files.

## Prohibited behaviors

- Auto-move, auto-copy, auto-rename, auto-delete.
- Silent folder restructuring.
- Content indexing or reading file bodies without a separate approved requirement.

## Initial rule conditions

- Extension equals.
- Filename contains.
- Filename wildcard (`*`, `?`).
- Entry kind equals.

Time and size filters are deferred.
