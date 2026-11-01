# Security and Data Safety

## 1. File safety invariants

DeskPilot is a visual organizer, not a file manager that reorganizes the user's physical folders.

Forbidden in the initial product:

- File.Move / Directory.Move
- File.Copy / Directory.Copy
- File.Delete / Directory.Delete
- Rename or overwrite operations
- Any shell command that performs the equivalent

Allowed:

- Enumerate metadata with appropriate permissions.
- Read file/folder names, paths, icons, timestamps, and sizes when available.
- Open a selected original path through the Windows default handler.
- Store and update DeskPilot visual membership and layout metadata.

Do not create an abstraction with a generic `ExecuteFileOperation` method. Keep the API surface read-only by design.

## 2. Path handling

- Normalize absolute paths in one Core value object.
- Compare Windows path identities case-insensitively.
- Do not assume a path exists merely because it is stored.
- Handle disconnected drives, removable media, access denied, long paths, junctions, and symlinks as explicit states.
- Do not resolve or traverse reparse points recursively without a bounded policy.
- Do not read document contents for classification in the initial scope.

## 3. Local data

- Store database under the user's local application data directory in the eventual installer.
- Do not store credentials; no account is required.
- Do not upload desktop filenames, task content, or usage telemetry by default.
- Protect backup files according to the user's local account permissions.
- Provide a clear export/backup destination and avoid overwriting user files silently.

## 4. Notifications

- Task reminders are local and must not require a cloud service.
- Do not show task text on the lock screen by default without user opt-in.
- Do not schedule duplicate reminders after restart or workspace mode switching.

## 5. Third-party dependencies

- Pin all NuGet package versions centrally.
- Review licenses and known vulnerabilities before adding dependencies.
- Do not add remote scripts, CDN dependencies, or runtime downloads without approval.

## 6. Failure handling

- A corrupt database must trigger a safe recovery path, not silent reset.
- Keep a backup before destructive schema upgrades.
- Missing files remain as unavailable references until the user removes them from DeskPilot's visual layout.
