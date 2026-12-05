using DeskPilot.Core.Files;

namespace DeskPilot.Desktop.ViewModels;

/// <summary>Unapplied rule edits. No repository or live workspace is mutated by this model.</summary>
public sealed class SettingsDraft(IEnumerable<ClassificationRule> rules)
{
    private readonly List<ClassificationRule> _rules = rules.ToList();
    public IReadOnlyList<ClassificationRule> Rules => _rules;
    public bool RulesChanged { get; private set; }
    public bool RestoreMissingCategories { get; private set; }
    public void Upsert(ClassificationRule rule)
    {
        var index = _rules.FindIndex(r => r.Id == rule.Id);
        if (index < 0) _rules.Add(rule); else _rules[index] = rule;
        RulesChanged = true;
    }
    public void Remove(Guid id) { RulesChanged |= _rules.RemoveAll(r => r.Id == id) > 0; }
    public void SetEnabled(Guid id, bool enabled)
    {
        var rule = _rules.Single(r => r.Id == id);
        Upsert(ClassificationRule.Restore(rule.Id, rule.Name, rule.Priority, enabled, rule.TargetZoneId, rule.Conditions, rule.IsBuiltIn));
    }
    public void RestoreDefaults()
    {
        _rules.RemoveAll(r => r.IsBuiltIn);
        _rules.AddRange(DefaultFileCategories.Rules());
        RulesChanged = true;
        RestoreMissingCategories = true;
    }
    public void Accept() { RulesChanged = false; RestoreMissingCategories = false; }
}