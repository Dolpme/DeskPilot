using DeskPilot.Core.Files;
using DeskPilot.Core.Workspaces;

namespace DeskPilot.Application.Services;

public sealed partial class WorkbenchService
{
    public Task ReconcileFileIdentitiesAsync(IEnumerable<FileEntry> entries, IReadOnlySet<NormalizedPath> missingPaths, CancellationToken cancellationToken = default)
    {
        var observed = entries.Where(e => !string.IsNullOrWhiteSpace(e.StableIdentity)).DistinctBy(e => e.Path).ToArray();
        return UpdateAsync(s =>
        {
            var candidates = observed.GroupBy(e => e.StableIdentity!).ToDictionary(g => g.Key, g => g.ToArray());
            var prior = s.Document.FileIdentities.GroupBy(r => r.Identity).ToDictionary(g => g.Key, g => g.ToArray());
            var renames = new Dictionary<NormalizedPath, NormalizedPath>();
            foreach (var (identity, targets) in candidates)
            {
                if (targets.Length != 1 || !prior.TryGetValue(identity, out var sources) || sources.Length != 1) continue;
                var source = NormalizedPath.From(sources[0].Path); var target = targets[0].Path;
                // Only a confirmed missing path and a unique observed identity permit remapping.
                // Hard links, inaccessible paths and pre-existing manual targets are never guessed.
                if (source == target || !missingPaths.Contains(source) || s.Memberships.Any(m => m.FilePath == target && m.Source == AssignmentSource.Manual)) continue;
                renames[source] = target;
            }
            var members = s.Memberships;
            var labels = s.Document.FileLabels;
            var options = s.Document.ZoneOptions;
            var references = s.Document.ReferencedFiles;
            if (renames.Count > 0)
            {
                var targets = renames.Values.ToHashSet();
                members = members.Where(m => !targets.Contains(m.FilePath)).Select(m => renames.TryGetValue(m.FilePath, out var target) ? m with { FilePath = target, UpdatedAt = clock.UtcNow } : m).ToArray();
                labels = labels.Select(l => renames.TryGetValue(NormalizedPath.From(l.Path), out var target) ? l with { Path = target.Value } : l)
                    .GroupBy(l => NormalizedPath.From(l.Path)).Select(g => new FileLabels(g.Key.Value, g.SelectMany(l => l.Tags).Distinct(StringComparer.OrdinalIgnoreCase).ToArray())).ToArray();
                options = options.Select(o => o.FolderPath is not null && renames.TryGetValue(NormalizedPath.From(o.FolderPath), out var target) ? o with { FolderPath = target.Value } : o).ToArray();
                references = references.Select(NormalizedPath.From).Select(p => renames.GetValueOrDefault(p, p)).Distinct().Select(p => p.Value).ToArray();
            }
            var identities = s.Document.FileIdentities.Where(r => !renames.ContainsKey(NormalizedPath.From(r.Path))).ToDictionary(r => NormalizedPath.From(r.Path));
            foreach (var entry in observed) identities[entry.Path] = new(entry.Path.Value, entry.StableIdentity!);
            var referenced = members.Select(m => m.FilePath).Concat(references.Select(NormalizedPath.From)).Concat(observed.Select(e => e.Path)).ToHashSet();
            var next = identities.Where(pair => referenced.Contains(pair.Key)).OrderBy(pair => pair.Key.Value, StringComparer.OrdinalIgnoreCase).Select(pair => pair.Value).ToArray();
            if (renames.Count == 0 && next.SequenceEqual(s.Document.FileIdentities)) return s;
            return s with { Memberships = members, Document = s.Document with { FileLabels = labels, ZoneOptions = options, ReferencedFiles = references, FileIdentities = next } };
        }, cancellationToken);
    }
}
