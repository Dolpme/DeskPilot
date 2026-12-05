using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using DeskPilot.Core.Files;
using DeskPilot.Core.Workspaces;

namespace DeskPilot.Desktop;

internal static class FileDialogs
{
    public static async Task EditZone(UiContext context, Guid? id = null, Window? owner = null)
    {
        var state = context.Service.State;
        var zone = state.Zones.FirstOrDefault(z => z.Id == id);
        var options = state.Document.ZoneOptions.FirstOrDefault(o => o.ZoneId == id);
        var name = Ui.Input("分区名称", zone?.Name);
        var folder = Ui.Input("文件夹映射路径（可选）", options?.FolderPath);
        var tags = Ui.Input("分区标签，以逗号分隔", string.Join(", ", options?.Tags ?? []));
        var visible = new CheckBox { Content = "在所有空间启用此分类", IsChecked = zone?.IsVisible ?? true };
        var sort = new ComboBox { ItemsSource = new[] { "名称", "最新修改", "类型", "自定义顺序" }, SelectedIndex = options?.Sort switch { "modified" => 1, "type" => 2, "custom" => 3, _ => 0 } };
        Window? dialog = null;
        var choose = Ui.Button("选择原始文件夹", () => context.Run(async () => { if (dialog is null) return; var chosen = await dialog.StorageProvider.OpenFolderPickerAsync(new() { Title = "映射原始目录，不复制内容", AllowMultiple = false }); if (chosen.FirstOrDefault()?.TryGetLocalPath() is string path) folder.Text = path; }));
        var fields = Ui.Stack(Ui.Label("名称", name), visible, Ui.Label("文件夹映射", folder), choose, Ui.Text("映射会读取原目录内容；不会复制、移动或删除文件。留空即为纯视觉分区。", "muted"), Ui.Label("分区标签", tags), Ui.Label("默认排序", sort));
        dialog = Dialogs.Form(id.HasValue ? "编辑分区" : "新建分区", fields, async () =>
        {
            var path = string.IsNullOrWhiteSpace(folder.Text) ? null : NormalizedPath.From(folder.Text).Value;
            var zoneId = id ?? await context.Service.AddZoneAsync(name.Text ?? "", path);
            var current = context.Service.State.Zones.First(z => z.Id == zoneId);
            await context.Service.SaveZoneAsync(current with
            {
                Name = name.Text ?? "",
                IsVisible = visible.IsChecked == true
            }, new(zoneId, path, (tags.Text ?? "").Split([',', '，'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries), options?.Columns ?? 3, sort.SelectedIndex switch
            {
                1 => "modified",
                2 => "type",
                3 => "custom",
                _ => "name"
            }));
            await context.Files.RefreshAsync();
        }, out _);
        dialog.Height = 640;
        await context.ShowDialog(dialog, owner);
    }
    public static async Task ManageZones(UiContext context)
    {
        var dialog = new Window { Title = "DeskPilot · 管理分区", Width = 620, Height = 540 };
        var rows = new StackPanel { Spacing = 12 };
        void Render()
        {
            rows.Children.Clear();
            rows.Children.Add(Ui.Text("显示与排序仅影响当前空间；移除分类会影响所有工作空间。", "muted"));
            foreach (var id in context.Service.State.ActiveProfile.ZoneIds.Concat(context.Service.State.Zones.OrderBy(z => z.SortOrder).Select(z => z.Id)).Distinct())
            {
                var zone = context.Service.State.Zones.First(z => z.Id == id);
                var visible = new CheckBox { Content = zone.Name, IsChecked = context.Service.State.ActiveProfile.ZoneIds.Contains(id) };
                visible.IsCheckedChanged += async (_, _) => await context.Run(async () =>
                {
                    var current = context.Service.State.ActiveProfile;
                    await context.Service.SaveProfileAsync(current with { ZoneIds = visible.IsChecked == true ? current.ZoneIds.Append(id).Distinct().ToArray() : current.ZoneIds.Where(z => z != id).ToArray() });
                });
                async Task Reorder(int delta)
                {
                    var p = context.Service.State.ActiveProfile;
                    var ids = p.ZoneIds.ToList();
                    var index = ids.IndexOf(id);
                    if (index < 0) return;
                    var target = Math.Clamp(index + delta, 0, ids.Count - 1);
                    ids.RemoveAt(index);
                    ids.Insert(target, id);
                    await context.Service.SaveProfileAsync(p with
                    {
                        ZoneIds = ids.ToArray()
                    });
                    Render();
                }
                var detach = Ui.Button("独立窗口", () => context.Run(async () =>
                {
                    var profile = context.Service.State.ActiveProfile;
                    var window = profile.Widgets.FirstOrDefault(w => w.ZoneId == id) ?? new WidgetState(Guid.NewGuid(), WidgetKind.FileBrowser, 120, 120, 720, 580, ZoneId: id);
                    await context.Service.SaveWidgetAsync(profile.Id, window with { IsVisible = true });
                    if (context.SwitchMode is not null) await context.SwitchMode(WorkspaceMode.Floating);
                    dialog.Close();
                }), "ghost");
                ToolTip.SetTip(detach, "高级：为此分类创建独立窗口；聚合文件工作区继续保留。");
                rows.Children.Add(Ui.Stack(Ui.Row(visible,detach),Ui.Row( Ui.Button("↑", () => context.Run(() => Reorder(-1))), Ui.Button("↓", () => context.Run(() => Reorder(1))), Ui.Button("编辑", () => context.Run(async () => { await EditZone(context, id, dialog); Render(); })),
                    Ui.Button("移除", () => context.Run(async () => { await RemoveZone(context, zone, dialog); Render(); })))));
            }
            rows.Children.Add(Ui.Button("＋ 新建分区", () => context.Run(async () => { await EditZone(context, owner: dialog); Render(); })));
        }
        Render();
        dialog.Content = new Border { Padding = new Thickness(20), Child = Ui.Scroll(rows) };
        await context.ShowDialog(dialog);
    }
    private static async Task RemoveZone(UiContext context, DesktopZone zone, Window owner)
    {
        var alternatives = context.Service.State.Zones.Where(z => z.Id != zone.Id).ToArray();
        var destination = new ComboBox
        {
            ItemsSource = new[] { "保留引用并重新分类；关闭自动分类时保持未分区" }.Concat(alternatives.Select(z => "归入：" + z.Name)).ToArray(),
            SelectedIndex = 0,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch
        };
        var fields = Ui.Stack(Ui.Text("从所有工作空间移除“" + zone.Name + "”及其规则和目录映射。已保存的文件引用与标签保留，原始文件不变。"),
            Ui.Label("原分区文件如何处理", destination));
        var dialog = Dialogs.Form("移除视觉分区", fields, async () =>
        {
            var target = destination.SelectedIndex > 0 ? alternatives[destination.SelectedIndex - 1].Id : (Guid?)null;
            await context.Service.DeleteZoneAsync(zone.Id, target);
            await context.Files.RefreshAsync();
        }, out _, "移除分区");
        dialog.Height = 340;
        await context.ShowDialog(dialog, owner);
    }
    public static async Task Rules(UiContext context)
    {
        var dialog = new Window { Title = "DeskPilot · 分类规则", Width = 650, Height = 560 };
        var rows = new StackPanel { Spacing = 12 };
        void Render()
        {
            rows.Children.Clear();
            rows.Children.Add(Ui.Text("全局规则：手动归属 → 用户规则 → 内置规则 → 未分类；同类规则按优先级匹配。", "muted"));
            rows.Children.Add(Ui.Button("＋ 新建规则", () => context.Run(async () => { await EditRule(context, null, dialog); Render(); }), "primary"));
            foreach (var rule in context.Service.State.Rules.OrderBy(r => r.IsBuiltIn).ThenByDescending(r => r.Priority))
            {
                var enabled = new CheckBox { Content = rule.Name, IsChecked = rule.IsEnabled };
                enabled.IsCheckedChanged += async (_, _) => await context.Run(async () => { await context.Service.SaveRuleAsync(ClassificationRule.Create(rule.Name, rule.Priority, rule.TargetZoneId, rule.Conditions, enabled.IsChecked == true, rule.Id, rule.IsBuiltIn)); await context.Files.RefreshAsync(); });
                rows.Children.Add(Ui.Panel(Ui.Stack(Ui.Row(enabled, Ui.Text("优先级 " + rule.Priority, "muted"), Ui.Button("编辑", () => context.Run(async () => { await EditRule(context, rule, dialog); Render(); })), Ui.Button("删除", () => context.Run(async () => { await context.Service.DeleteRuleAsync(rule.Id); await context.Files.RefreshAsync(); Render(); }))), Ui.Text(string.Join(" AND ", rule.Conditions.Select(c => c.Type + ": " + c.Value)), "muted"))));
            }
        }
        Render();
        dialog.Content = new Border { Padding = new Thickness(20), Child = Ui.Scroll(rows) };
        await context.ShowDialog(dialog);
    }
    private static async Task EditRule(UiContext context, ClassificationRule? rule, Window owner)
    {
        var zones = context.Service.State.Zones.ToArray();
        if (zones.Length == 0)
            throw new ArgumentException("请先创建分区。");
        var name = Ui.Input("规则名称", rule?.Name);
        var priority = new NumericUpDown { Minimum = int.MinValue, Maximum = int.MaxValue, Value = rule?.Priority ?? 10, Width = 120 };
        var target = new ComboBox { ItemsSource = zones.Select(z => z.Name).ToArray(), SelectedIndex = rule is null ? 0 : Array.FindIndex(zones, z => z.Id == rule.TargetZoneId) };
        var enabled = new CheckBox { Content = "启用规则", IsChecked = rule?.IsEnabled ?? true };
        var rows = new StackPanel { Spacing = 8 };
        var fields = new List<(ComboBox Type, TextBox Value)>();
        void Add(ClassificationCondition? condition = null)
        {
            var type = new ComboBox { ItemsSource = new[] { "扩展名相等", "文件名包含", "文件名通配符", "条目类型（File/Directory/Shortcut）" }, SelectedIndex = (int)(condition?.Type ?? ClassificationConditionType.ExtensionEquals), Width = 205 };
            var value = Ui.Input("例如 pdf、report、*.pdf 或 File", condition?.Value);
            var item = (type, value);
            fields.Add(item);
            var row = Ui.Stack(type, value);
            row.Tag = item;
            var remove = Ui.Action("移除", () => { fields.Remove(item); rows.Children.Remove(row); });
            row.Children.Add(remove);
            rows.Children.Add(row);
        }
        foreach (var condition in rule?.Conditions ?? [ClassificationCondition.Create(ClassificationConditionType.ExtensionEquals, "pdf")])
            Add(condition);
        var content = Ui.Stack(Ui.Label("名称", name), Ui.Row(Ui.Label("目标分区", target), Ui.Label("优先级", priority)), enabled, Ui.Text("所有条件必须同时匹配；通配符支持 * 和 ?。", "muted"), rows, Ui.Action("＋ 添加条件", () => Add()));
        var dialog = Dialogs.Form(rule is null ? "新建规则" : "编辑规则", content, () => context.Service.SaveRuleAsync(ClassificationRule.Create(name.Text ?? "", (int)(priority.Value ?? 0), zones[target.SelectedIndex].Id, fields.Select(f => ClassificationCondition.Create((ClassificationConditionType)f.Type.SelectedIndex, f.Value.Text ?? "")), enabled.IsChecked == true, rule?.Id, rule?.IsBuiltIn ?? false)), out _);
        await context.ShowDialog(dialog, owner);
        await context.Files.RefreshAsync();
    }
    public static async Task Preview(UiContext context)
    {
        await context.Files.RefreshAsync();
        var entries = context.Files.Files.Select(f => f.Entry).ToArray();
        var preview = context.Service.PreviewClassification(entries);
        var proposed = preview.Count(p => p.Disposition == ClassificationDisposition.Proposed);
        var rows = new StackPanel { Spacing = 8 };
        rows.Children.Add(Ui.Text($"{proposed} 项建议 · {preview.Count(p => p.Disposition == ClassificationDisposition.ManualAssignmentPreserved)} 项保留手动归属", "heading"));
        rows.Children.Add(Ui.Text("应用后只更新 DeskPilot 的视觉归属，原始文件路径和内容保持不变。", "muted"));
        foreach (var p in preview.Take(500))
            rows.Children.Add(Ui.Text(p.Entry.Name + " → " + (p.TargetZoneId is Guid id ? context.Service.State.Zones.First(z => z.Id == id).Name : "未匹配") + (p.Disposition == ClassificationDisposition.ManualAssignmentPreserved ? "（手动归属保留）" : "")));
        if (preview.Count > 500)
            rows.Children.Add(Ui.Text("预览显示前 500 项；应用会处理所有匹配项。", "muted"));
        var dialog = Dialogs.Form("分类预览", rows, async () => { await context.Service.ApplyClassificationAsync(entries); await context.Files.RefreshAsync(); }, out var apply, "应用视觉归属");
        apply.IsEnabled = proposed > 0;
        dialog.Width = 700;
        await context.ShowDialog(dialog);
    }
}
