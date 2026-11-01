# ADR-0002: File organization is visual-only

- Status: Accepted
- Date: 2026-11-01

## Context

The product should organize a cluttered desktop without breaking original paths, references, or project structures. Work documents may include CAD drawings and linked assets.

## Decision

DeskPilot stores path references, zone membership, and visual coordinates only. Classification returns proposals. Applying a proposal updates DeskPilot's own database only. The initial application exposes no file move/copy/rename/delete port.

## Consequences

- Existing applications continue to see original file paths.
- DeskPilot cannot physically clean directories in the initial scope.
- Missing files can remain as unavailable visual references.
- Any future physical file operation requires a separate product decision and ADR.
