# ADR-0003: Build a fully local task system

- Status: Accepted
- Date: 2026-11-01

## Context

The user selected a self-built local task system rather than integrating TickTick.

## Decision

Tasks are stored locally in SQLite. No TickTick account, API, cloud synchronization, or external task provider is required for core behavior.

## Consequences

- Offline task CRUD is possible.
- Cross-device synchronization is out of scope.
- Reminder delivery must be implemented and validated locally.
- Task UX may be inspired by TickTick but must not copy proprietary assets or branding.
