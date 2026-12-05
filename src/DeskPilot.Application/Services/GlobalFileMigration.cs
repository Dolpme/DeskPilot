using DeskPilot.Core.Files;
using DeskPilot.Core.Workspaces;

namespace DeskPilot.Application.Services;

public static class GlobalFileMigration
{
    public static WorkbenchState Upgrade(WorkbenchState state, DateTimeOffset now)
    {
        if (state.Document.Version == 2 && state.Document.DefaultRulesVersion >= DefaultFileCategories.Version)
            return state;
        var defaults = DefaultFileCategories.Zones(now);
        var map = new Dictionary<Guid, Guid>();
        foreach (var zone in state.Zones)
        {
            var name = zone.Name;
            foreach (var profile in state.Document.Profiles)
                if (name.StartsWith(profile.Name + " · ", StringComparison.Ordinal)) name = name[(profile.Name.Length + 3)..];
            if (name == "收纳") name = "未分类";
            // Folder portals remain distinct so multiple original directory mappings are not lost.
            var alias = state.Document.ZoneOptions.Any(o => o.ZoneId == zone.Id && o.FolderPath is not null) ? null : defaults.FirstOrDefault(z => z.Name == name);
            map[zone.Id] = alias?.Id ?? zone.Id;
        }
        var custom = state.Zones.Where(z => map[z.Id] == z.Id && defaults.All(d => d.Id != z.Id)).Select((z, i) => z with { SortOrder = 10 + i });
        var zones = defaults.Concat(custom).ToArray();
        var conflicts = new List<FileMigrationConflict>();
        var manual = state.Memberships.Where(m => m.Source == AssignmentSource.Manual).GroupBy(m => m.FilePath).Select(group =>
        {
            var chosen = group.OrderByDescending(m => m.UpdatedAt).ThenBy(m => m.ZoneId).First();
            var candidates = group.Select(m => m.ZoneId).Distinct().ToArray();
            if (candidates.Length > 1) conflicts.Add(new(group.Key.Value, map[chosen.ZoneId], candidates, "Latest manual assignment retained; alternatives preserved in migration backup."));
            return chosen with { ZoneId = map[chosen.ZoneId] };
        }).ToArray();
        var profiles = state.Document.Profiles.Select(p =>
        {
            var files = p.Widgets.Where(w => w.Kind == WidgetKind.FileBrowser).ToArray();
            var aggregate = files.FirstOrDefault(w => w.ZoneId is null) ?? new WidgetState(Guid.NewGuid(), WidgetKind.FileBrowser, 460, 100, 760, 620);
            return p with
            {
                ZoneIds = zones.Select(z => z.Id).ToArray(),
                Widgets = p.Widgets.Where(w => w.Kind != WidgetKind.FileBrowser).Append(aggregate with { IsVisible = true, ZoneId = null }).ToArray(),
                FileView = p.FileView ?? new()
            };
        }).ToArray();
        var userRules = state.Rules.Where(r => !r.IsBuiltIn).Select(r => ClassificationRule.Restore(r.Id, r.Name, r.Priority, r.IsEnabled, map[r.TargetZoneId], r.Conditions));
        return state with
        {
            Zones = zones, Memberships = manual, Rules = userRules.Concat(DefaultFileCategories.Rules()).ToArray(),
            Document = state.Document with
            {
                Version = 2, DefaultRulesVersion = DefaultFileCategories.Version, AutoClassify = true,
                Profiles = profiles,
                ZoneOptions = state.Document.ZoneOptions.Select(o => o with { ZoneId = map[o.ZoneId] }).DistinctBy(o => o.ZoneId).ToArray(),
                FileMigration = state.Document.Profiles.Length == 0 ? null : new(now, map, conflicts.ToArray())
            }
        };
    }
}
