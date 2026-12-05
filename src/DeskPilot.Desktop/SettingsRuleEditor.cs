using Avalonia;
using Avalonia.Controls;
using DeskPilot.Core.Files;
using DeskPilot.Desktop.Controls;
using DeskPilot.Desktop.ViewModels;
using DeskPilot.Desktop.Views;

namespace DeskPilot.Desktop;

internal static class SettingsRuleEditor
{
    public static void Bind(UiContext context, Window owner, SettingsSurface surface, SettingsDraft draft)
    {
        var rows = surface.FindControl<StackPanel>("RuleRows")!;
        DesktopZone[] Zones() => context.Service.State.Zones.Concat(draft.RestoreMissingCategories
            ? DefaultFileCategories.Zones(DateTimeOffset.UtcNow).Where(z => context.Service.State.Zones.All(e => e.Id != z.Id)) : []).ToArray();
        void Render()
        {
            rows.Children.Clear();
            var zones = Zones();
            foreach (var group in draft.Rules.OrderBy(r => r.IsBuiltIn).ThenByDescending(r => r.Priority)
                         .GroupBy(r => r.IsBuiltIn ? r.TargetZoneId : r.Id))
            {
                var rules = group.ToArray();
                var first = rules[0];
                var title = first.IsBuiltIn ? zones.FirstOrDefault(z => z.Id == first.TargetZoneId)?.Name ?? "未找到分类" : first.Name;
                var extensions = rules.SelectMany(r => r.Conditions).Where(c => c.Type == ClassificationConditionType.ExtensionEquals).Select(c => "." + c.Value.TrimStart('.')).Distinct().ToArray();
                var description = extensions.Length > 0 ? string.Join("  ", extensions) : string.Join("；", first.Conditions.Select(c => c.Value));
                bool? enabled = rules.All(r => r.IsEnabled) ? true : rules.All(r => !r.IsEnabled) ? false : null;
                rows.Children.Add(new RuleSummaryRow(title + (first.IsBuiltIn ? " · 内置" : " · 自定义"), description, enabled,
                    on => { foreach (var rule in rules) draft.SetEnabled(rule.Id, on); },
                    async () =>
                    {
                        await EditGroup(context, owner, draft, rules, Zones());
                        Render();
                    }));
            }
        }
        surface.FindControl<Button>("RuleReset")!.Click += (_, _) => { draft.RestoreDefaults(); Render(); };
        surface.FindControl<Button>("RuleAdd")!.Click += async (_, _) =>
        {
            await Edit(context, owner, draft, null, Zones());
            Render();
        };
        Render();
    }
    private static async Task EditGroup(UiContext context, Window owner, SettingsDraft draft, ClassificationRule[] rules, DesktopZone[] zones)
    {
        if (rules.Length == 1) { await Edit(context, owner, draft, rules[0], zones); return; }
        var list = new StackPanel { Spacing = 8 };
        Window? dialog = null;
        foreach (var rule in rules)
        {
            var row = new Grid { ColumnDefinitions = new("*,Auto,Auto"), ColumnSpacing = 8 };
            row.Children.Add(Ui.Text(rule.Name));
            var edit = Ui.Button("编辑", async () => await Edit(context, dialog ?? owner, draft, draft.Rules.Single(r => r.Id == rule.Id), zones), "ghost");
            Grid.SetColumn(edit, 1); row.Children.Add(edit);
            var remove = Ui.Action("移除", () => { draft.Remove(rule.Id); list.Children.Remove(row); }, "ghost");
            Grid.SetColumn(remove, 2); row.Children.Add(remove); list.Children.Add(row);
        }
        dialog = Dialogs.Form("编辑分类规则草稿", list, () => Task.CompletedTask, out _, "返回设置");
        await context.ShowDialog(dialog, owner);
    }
    private static async Task Edit(UiContext context, Window owner, SettingsDraft draft, ClassificationRule? rule, DesktopZone[] zones)
    {
        var name = Ui.Input("规则名称", rule?.Name);
        var target = new ComboBox { ItemsSource = zones.Select(z => z.Name).ToArray(), SelectedIndex = rule is null ? 0 : Array.FindIndex(zones, z => z.Id == rule.TargetZoneId) };
        var priority = new NumericUpDown { Minimum = int.MinValue, Maximum = int.MaxValue, Value = rule?.Priority ?? 100 };
        var enabled = new CheckBox { Content = "启用规则", IsChecked = rule?.IsEnabled ?? true };
        var rows = new StackPanel { Spacing = 8 };
        var fields = new List<(ComboBox Type, TextBox Value)>();
        void Add(ClassificationCondition? condition = null)
        {
            var type = new ComboBox { ItemsSource = new[] { "扩展名相等", "文件名包含", "文件名通配符", "条目类型（File/Directory/Shortcut）" }, SelectedIndex = (int)(condition?.Type ?? ClassificationConditionType.ExtensionEquals) };
            var value = Ui.Input("例如 pdf、report、*.pdf 或 File", condition?.Value);
            var item = (type, value); fields.Add(item);
            var row = Ui.Stack(type, value);
            row.Children.Add(Ui.Action("移除此条件", () => { fields.Remove(item); rows.Children.Remove(row); }, "ghost"));
            rows.Children.Add(row);
        }
        foreach (var condition in rule?.Conditions ?? []) Add(condition);
        if (rule is null) Add();
        var fieldsView = Ui.Stack(Ui.Label("名称", name), Ui.Label("目标分类", target), Ui.Label("优先级", priority), enabled,
            Ui.Text("所有条件必须同时匹配；此窗口只修改设置草稿。", "muted"), rows, Ui.Action("添加条件", () => Add(), "ghost"));
        var dialog = Dialogs.Form("分类规则草稿", fieldsView, () =>
        {
            if (target.SelectedIndex < 0) throw new InvalidOperationException("请选择有效的目标分类。");
            draft.Upsert(ClassificationRule.Create(name.Text ?? "", (int)(priority.Value ?? 0), zones[target.SelectedIndex].Id,
                fields.Select(f => ClassificationCondition.Create((ClassificationConditionType)f.Type.SelectedIndex, f.Value.Text ?? "")), enabled.IsChecked == true, rule?.Id, rule?.IsBuiltIn ?? false));
            return Task.CompletedTask;
        }, out _, "保留到草稿");
        await context.ShowDialog(dialog, owner);
    }
}