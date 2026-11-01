# Feature Spec: Local Task Management

## User promise

A TickTick-inspired task experience that is fully local and available in both workspace modes.

## Initial task fields

- Title and notes.
- List/category.
- Priority: none/low/medium/high.
- Due date and reminder time.
- Recurrence metadata.
- Completion state and completion timestamp.
- Tags, subtasks, completion history, and recurrence series links are persisted in the shared workbench document.

## Smart views

- Inbox.
- Today.
- Upcoming.
- Overdue.
- Completed.
- User-defined lists.

## Consistency rule

Unified and Floating Todo components must call the same application services and repository. Never maintain separate task stores per widget or layout.
