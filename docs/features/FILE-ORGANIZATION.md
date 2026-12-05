# Feature Spec: Visual File Organization

## User promise

DeskPilot makes files easier to find without changing where those files are stored.

## Required behaviors

- Categories, rules and memberships are global visual data; workspaces store only visible categories and view/layout settings.
- First run seeds ten versioned default categories/rules and scans user/public desktop plus explicitly mapped folders only.
- Grouped and tab views share one FileWorkspace; Floating Desktop creates one aggregate file window by default.
- Entries retain original absolute paths.
- Manual assignment takes precedence over automatic classification.
- Rule evaluation is deterministic: manual > user rules > built-in rules > uncategorized, descending priority and stable name within each family.
- Conditions inside one rule are AND.
- Applying a classification changes only the DeskPilot database.
- Folder portals browse existing folders without importing or moving content.
- Unavailable paths remain visible with an unavailable state.
- Rule changes invalidate computed memberships, retaining manual memberships; refresh recomputes enabled automatic classification.
- Custom order persists manual slot indices without changing original files.
- Unique supported platform file identities can reconcile external renames only after a confirmed missing source; ambiguity never overwrites a manual target.
- Edited, disabled and deleted built-in rules are not restored during an ordinary restart.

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
