using DeskPilot.Core.Workspaces;
using DeskPilot.Core.Files;

namespace DeskPilot.Application.Services;

public sealed partial class WorkbenchService
{
    public Task SaveNoteAsync(StickyNote note, CancellationToken cancellationToken = default) => UpdateAsync(s =>
        s with
        {
            Document = s.Document with
            {
                Notes = Upsert(s.Document.Notes, note with
                {
                    UpdatedAt = clock.UtcNow
                }, n => n.Id)
            }
        }, cancellationToken);
    public Task DeleteNoteAsync(Guid id, CancellationToken cancellationToken = default) => UpdateAsync(s => s with
    {
        Document = s.Document with
        {
            Notes = s.Document.Notes.Where(n => n.Id != id).ToArray(),
            Profiles = s.Document.Profiles.Select(p => p with { Widgets = p.Widgets.Where(w => w.NoteId != id).ToArray() }).ToArray()
        }
    }, cancellationToken);
    public Task SaveLauncherAsync(Launcher launcher, CancellationToken cancellationToken = default) => UpdateAsync(s =>
    {
        var index = Array.FindIndex(s.Document.Launchers, l => l.Id == launcher.Id);
        var launchers = s.Document.Launchers.ToArray();
        if (index < 0)
            launchers = [.. launchers, launcher];
        else
            launchers[index] = launcher;
        return s with
        {
            Document = s.Document with
            {
                Launchers = launchers
            }
        };
    }, cancellationToken);
    public Task DeleteLauncherAsync(Guid id, CancellationToken cancellationToken = default) => UpdateAsync(s => s with { Document = s.Document with { Launchers = s.Document.Launchers.Where(l => l.Id != id).ToArray() } }, cancellationToken);
    public Task ReorderLauncherAsync(Guid id, int index, CancellationToken cancellationToken = default) => UpdateAsync(s =>
    {
        var list = s.Document.Launchers.ToList();
        var item = list.First(l => l.Id == id);
        list.Remove(item);
        list.Insert(Math.Clamp(index, 0, list.Count), item);
        return s with
        {
            Document = s.Document with
            {
                Launchers = list.ToArray()
            }
        };
    }, cancellationToken);
    public async Task<Guid> AddZoneAsync(string name, string? folder = null, CancellationToken cancellationToken = default)
    {
        var zone = DesktopZone.Create(name, State.Zones.Length, clock.UtcNow);
        var path = folder is null ? null : NormalizedPath.From(folder).Value;
        await UpdateAsync(s => s with
        {
            Zones = [.. s.Zones, zone],
            Document = s.Document with
            {
                ZoneOptions = [.. s.Document.ZoneOptions, new(zone.Id, path)],
                Profiles = s.Document.Profiles.Select(p => p with
                {
                    ZoneIds = [.. p.ZoneIds, zone.Id],
                    Widgets = p.Widgets
                }).ToArray()
            }
        }, cancellationToken).ConfigureAwait(false);
        return zone.Id;
    }
    public Task SaveZoneAsync(DesktopZone zone, ZoneOptions options, CancellationToken cancellationToken = default) => UpdateAsync(s =>
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(zone.Name);
        if (options.ZoneId != zone.Id)
            throw new ArgumentException("Zone options mismatch.");
        return s with
        {
            Zones = Upsert(s.Zones, zone with
            {
                Name = zone.Name.Trim()
            }, z => z.Id),
            Document = s.Document with
            {
                ZoneOptions = Upsert(s.Document.ZoneOptions, options, o => o.ZoneId)
            }
        };
    }, cancellationToken);
    public Task DeleteZoneAsync(Guid id, CancellationToken cancellationToken = default) => DeleteZoneAsync(id, null, cancellationToken);
    public Task DeleteZoneAsync(Guid id, Guid? reassignToZoneId, CancellationToken cancellationToken = default) => UpdateAsync(s =>
    {
        if (s.Zones.All(z => z.Id != id)) return s;
        if (reassignToZoneId is Guid target && (target == id || s.Zones.All(z => z.Id != target)))
            throw new ArgumentException("请选择仍然存在的其他分区。");
        var affected = s.Memberships.Where(m => m.ZoneId == id).ToArray();
        return s with
        {
            Zones = s.Zones.Where(z => z.Id != id).ToArray(),
            Memberships = s.Memberships.Where(m => m.ZoneId != id).Concat(reassignToZoneId is Guid destination
                ? affected.Select(m => m with { ZoneId = destination, Source = AssignmentSource.Manual, UpdatedAt = clock.UtcNow }) : []).ToArray(),
            Rules = s.Rules.Where(r => r.TargetZoneId != id).ToArray(),
            Document = s.Document with
            {
                ReferencedFiles = RememberFiles(s.Document.ReferencedFiles, affected.Select(m => m.FilePath)),
                ZoneOptions = s.Document.ZoneOptions.Where(o => o.ZoneId != id).ToArray(),
                Profiles = s.Document.Profiles.Select(p => p with { ZoneIds = p.ZoneIds.Where(z => z != id).ToArray(), Widgets = p.Widgets.Where(w => w.ZoneId != id).ToArray() }).ToArray()
            }
        };
    }, cancellationToken);
    public Task AssignFilesAsync(IEnumerable<string> paths, Guid zoneId, CancellationToken cancellationToken = default)
    {
        var normalized = paths.Select(NormalizedPath.From).Distinct().ToArray();
        return UpdateAsync(s =>
        {
            if (s.Zones.All(z => z.Id != zoneId))
                throw new ArgumentException("分区已不存在。");
            var members = s.Memberships.Where(m => !normalized.Contains(m.FilePath)).Concat(normalized.Select(path => VisualMembership.Create(path.Value, zoneId, 0, 0, AssignmentSource.Manual, clock.UtcNow))).ToArray();
            return s with
            {
                Memberships = members,
                Document = s.Document with { ReferencedFiles = RememberFiles(s.Document.ReferencedFiles, normalized) }
            };
        }, cancellationToken);
    }
    public Task RemoveMembershipAsync(string path, CancellationToken cancellationToken = default) => UpdateAsync(s => s with { Memberships = s.Memberships.Where(m => m.FilePath != NormalizedPath.From(path)).ToArray() }, cancellationToken);
    public Task ArrangeFilesAsync(Guid zoneId, IEnumerable<string> paths, CancellationToken cancellationToken = default)
    {
        var order = paths.Select(NormalizedPath.From).Distinct().ToArray();
        return UpdateAsync(s =>
        {
            if (!s.Zones.Any(z => z.Id == zoneId))
                throw new ArgumentException("分类已不存在。");
            var selected = order.ToHashSet();
            var options = s.Document.ZoneOptions.FirstOrDefault(o => o.ZoneId == zoneId) ?? new(zoneId);
            return s with
            {
                Memberships = s.Memberships.Where(m => !selected.Contains(m.FilePath)).Concat(order.Select((p, i) => VisualMembership.Create(p.Value, zoneId, i, 0, AssignmentSource.Manual, clock.UtcNow))).ToArray(),
                Document = s.Document with
                {
                    ZoneOptions = Upsert(s.Document.ZoneOptions, options with { Sort = "custom" }, o => o.ZoneId),
                    ReferencedFiles = RememberFiles(s.Document.ReferencedFiles, order)
                }
            };
        }, cancellationToken);
    }
    public Task SetFileLabelsAsync(string path, IEnumerable<string> tags, CancellationToken cancellationToken = default) => UpdateAsync(s =>
        s with
        {
            Document = s.Document with
            {
                FileLabels = s.Document.FileLabels.Where(f => NormalizedPath.From(f.Path) != NormalizedPath.From(path)).Append(new(NormalizedPath.From(path).Value, CleanTags(tags))).ToArray()
            }
        }, cancellationToken);
    private static string[] RememberFiles(IEnumerable<string> existing, IEnumerable<NormalizedPath> added) =>
        existing.Select(NormalizedPath.From).Concat(added).Distinct().Select(path => path.Value).ToArray();
    // Computed memberships are a cache of the ordered rule set, not independent assignments.
    public Task SaveRuleAsync(ClassificationRule rule, CancellationToken cancellationToken = default) => UpdateAsync(s => s with { Rules = Upsert(s.Rules, rule, r => r.Id), Memberships = s.Memberships.Where(m => m.Source == AssignmentSource.Manual).ToArray() }, cancellationToken);
    public Task DeleteRuleAsync(Guid id, CancellationToken cancellationToken = default) => UpdateAsync(s => s with { Rules = s.Rules.Where(r => r.Id != id).ToArray(), Memberships = s.Memberships.Where(m => m.Source == AssignmentSource.Manual).ToArray() }, cancellationToken);
    public IReadOnlyList<ClassificationPreviewItem> PreviewClassification(IEnumerable<FileEntry> entries) =>
        ClassificationEvaluator.Preview(entries, State.Zones, State.Rules, State.Memberships);
    public Task ApplyClassificationAsync(IEnumerable<FileEntry> entries, CancellationToken cancellationToken = default, Guid? expectedProfileId = null)
    {
        var snapshot = entries.ToArray();
        return UpdateAsync(s =>
        {
            if (expectedProfileId.HasValue && s.Document.ActiveProfileId != expectedProfileId)
                return s;
            var proposals = ClassificationEvaluator.Preview(snapshot, s.Zones, s.Rules, s.Memberships).Where(p => p.Disposition == ClassificationDisposition.Proposed).ToArray();
            var evaluatedPaths = snapshot.Select(e => e.Path).ToHashSet();
            var retained = s.Memberships.Where(m => m.Source == AssignmentSource.Manual || !evaluatedPaths.Contains(m.FilePath)).ToArray();
            if (proposals.Length == 0 && retained.Length == s.Memberships.Length)
                return s;
            var paths = proposals.Select(p => p.Entry.Path).ToHashSet();
            var previous = s.Memberships.ToDictionary(m => m.FilePath);
            var computed = proposals.Select(p => previous.TryGetValue(p.Entry.Path, out var old) && old.Source == AssignmentSource.ClassificationRule && old.ZoneId == p.TargetZoneId
                ? old : VisualMembership.Create(p.Entry.Path.Value, p.TargetZoneId!.Value, 0, 0, AssignmentSource.ClassificationRule, clock.UtcNow)).ToArray();
            var next = retained.Where(m => !paths.Contains(m.FilePath)).Concat(computed).ToArray();
            if (next.Length == s.Memberships.Length && next.All(m => previous.TryGetValue(m.FilePath, out var old) && old == m))
                return s;
            return s with
            {
                Memberships = next
            };
        }, cancellationToken);
    }
}
