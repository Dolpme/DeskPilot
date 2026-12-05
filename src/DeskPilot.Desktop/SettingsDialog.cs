using Avalonia;
using Avalonia.Controls;
using DeskPilot.Core.Workspaces;
using DeskPilot.Windows;
using Avalonia.Platform.Storage;
using Avalonia.Media;
using Avalonia.Styling;
using DeskPilot.Desktop.ViewModels;

namespace DeskPilot.Desktop;

internal static class SettingsDialog
{
    public static async Task Open(UiContext context, WorkspacePresenter presenter)
    {
        await presenter.FlushAsync();
        var state = context.Service.State;
        var profile = state.ActiveProfile;
        var draft = new SettingsDraft(state.Rules);
        var name = Ui.Input("工作空间名称", profile.Name);
        var theme = new ComboBox { ItemsSource = new[] { "暖色深色", "暖色浅色", "跟随系统" }, SelectedIndex = profile.Theme switch { "light" => 1, "system" => 2, _ => 0 } };
        var opacity = new Slider { Minimum = 0.35, Maximum = 1, Value = profile.Opacity };
        var opacityLabel = Ui.Text($"{profile.Opacity:P0}", "muted");
        opacity.PropertyChanged += (_, e) => { if (e.Property == Slider.ValueProperty) opacityLabel.Text = $"{opacity.Value:P0}"; };
        var clock = new CheckBox { Content = "显示时间和日期", IsChecked = state.Document.ShowClock };
        var motion = new CheckBox { Content = "减少动画", IsChecked = state.Document.ReducedMotion };
        var auto = new CheckBox { Content = "自动应用全局视觉分类规则", IsChecked = state.Document.AutoClassify };
        var startup = new CheckBox { Content = "登录 Windows 后在后台启动", IsChecked = state.Document.StartupEnabled };
        var reminders = new CheckBox { Content = "启用本地任务提醒", IsChecked = state.Document.RemindersEnabled };
        var hotkey = Ui.Input("例如 Ctrl+Alt+Space", state.Document.Hotkey);
        startup.IsEnabled = hotkey.IsEnabled = !context.IsolatedRun;
        if (context.IsolatedRun)
        {
            ToolTip.SetTip(startup, "隔离运行不会修改 Windows 开机启动项。");
            ToolTip.SetTip(hotkey, "隔离运行不注册全局快捷键。");
        }
        var widgets = new StackPanel { Spacing = 6 };
        var visibility = new Dictionary<Guid, CheckBox>();
        foreach (var widget in profile.Widgets)
        {
            var check = new CheckBox { Content = WidgetFactory.Title(context, widget), IsChecked = widget.IsVisible };
            visibility[widget.Id] = check;
            widgets.Children.Add(check);
        }
        var categories = new Dictionary<Guid, CheckBox>();
        var categoryPanel = new WrapPanel();
        foreach (var category in state.Zones.OrderBy(z => z.SortOrder))
        {
            var check = new CheckBox { Content = category.Name, IsChecked = profile.ZoneIds.Contains(category.Id), Margin = new Thickness(0, 0, 16, 8) };
            categories[category.Id] = check; categoryPanel.Children.Add(check);
        }
        Window? dialog = null;
        var appearance = Ui.Stack(Ui.Label("当前工作空间", name), Ui.Label("主题", theme), Ui.Label("整合窗口透明度", opacity), opacityLabel, clock, motion, auto, Ui.Text("自动分类仅更新视觉归属，手动归属仍优先。", "muted"), Ui.Text("显示的组件", "heading"), widgets, Ui.Text("分类显示可在桌面文件管理页调整。", "muted"),
            Ui.Button(profile.Mode == WorkspaceMode.Unified ? "切换到自由桌面" : "切换到整合工作台", () => context.Run(async () => { if (dialog is not null) dialog.Close(); await presenter.SwitchModeAsync(profile.Mode == WorkspaceMode.Unified ? WorkspaceMode.Floating : WorkspaceMode.Unified); }), "primary"));
        var system = Ui.Stack(reminders, Ui.Text("提醒要求 DeskPilot 正在运行。关闭主窗口会收起到托盘；选择“退出”会停止提醒。Windows 的通知与专注设置可能抑制托盘通知。", "muted"), startup, Ui.Label("全局唤出快捷键", hotkey), Ui.Text(context.Platform?.HotkeyError ?? "快捷键使用 Ctrl、Alt、Shift 及一个字母、数字或 Space。", "muted"),
            Ui.Button("测试 Windows 通知", () => { context.Platform?.NotifyReminder(1); context.Report("已请求显示一条不含任务正文的 Windows 通知。"); return Task.CompletedTask; }), Ui.Button("查看完成历史", () => context.Run(() => History(context, dialog))), Ui.Text("隐私", "heading"), Ui.Text("无账号、无云同步、无遥测。系统通知只显示任务数量，不包含任务正文。文件分类不读取文档正文。", "muted"));
        async Task<string?> SavePath(bool config)
        {
            if (dialog is null)
                return null;
            var file = await dialog.StorageProvider.SaveFilePickerAsync(new()
            {
                Title = config ? "导出配置" : "备份完整数据",
                SuggestedFileName = $"DeskPilot-{(config ? "config" : "backup")}-{DateTime.Now:yyyyMMdd-HHmmss}.{(config ? "json" : "db")}",
                DefaultExtension = config ? "json" : "db"
            });
            return file?.TryGetLocalPath();
        }
        async Task<string?> OpenPath(string title)
        {
            if (dialog is null)
                return null;
            var files = await dialog.StorageProvider.OpenFilePickerAsync(new()
            {
                Title = title,
                AllowMultiple = false
            });
            return files.FirstOrDefault()?.TryGetLocalPath();
        }
        var data = Ui.Stack(Ui.Text("本地数据与恢复", "heading"), Ui.Text(context.DataDirectory, "muted"), Ui.Button("打开数据目录", () => context.Run(() => context.Catalog.OpenAsync(context.DataDirectory))),
            Ui.Button("创建完整备份", () => context.Run(async () => { await presenter.FlushAsync(); var path = await SavePath(false); if (path is not null) { await context.Service.BackupAsync(path); context.Report("完整备份已创建：" + path); } })),
            Ui.Button("恢复完整备份", () => context.Run(async () => { var path = await OpenPath("选择 DeskPilot 备份数据库"); if (path is not null && await Dialogs.Confirm(context, "恢复完整数据", "恢复会替换当前任务、便签、分区和布局，并应用备份中的快捷键和开机启动设置。操作前会在数据目录保留恢复前副本。", dialog)) { await presenter.FlushAsync(); try { await context.RestoreAsync(path); } finally { await context.Files.RefreshAsync(); dialog?.Close(); } context.Report("备份恢复完成。恢复前副本已保留。 "); } })),
            Ui.Button("导出配置", () => context.Run(async () => { var path = await SavePath(true); if (path is not null) { await context.Service.ExportConfigurationAsync(path); context.Report("配置已导出：" + path); } })),
            Ui.Button("导入配置", () => context.Run(async () => { var path = await OpenPath("选择 DeskPilot 配置 JSON"); if (path is not null && await Dialogs.Confirm(context, "导入配置", "应用外观、组件、分区、规则和快捷入口配置。任务和便签正文会保留。", dialog)) { await presenter.FlushAsync(); await context.Service.ImportConfigurationAsync(path); await context.Files.RefreshAsync(); dialog?.Close(); context.Report("配置已导入。 "); } })),
            Ui.Text("备份和导出不会静默覆盖已有文件，请使用新的文件名。数据库升级和恢复前副本保存在数据目录。备份包含个人任务和便签，请妥善保管。", "muted"));
        var about = Ui.Stack(Ui.Text("DeskPilot R2", "heading"), Ui.Text("Windows 个人桌面工作台。两种呈现，共享一份本地数据。"), Ui.Text("文件整理只保存视觉归属。删除分区或移除引用不会删除原文件。"), Ui.Text("自由桌面支持普通悬浮及桌面宿主附着。桌面嵌入受 Explorer 宿主和 DPI 兼容性限制，失败时恢复普通悬浮并显示原因。", "muted"), Ui.Text("未配置签名证书。项目许可证待用户选择；随附第三方依赖声明。", "muted"));
        var surface = new Views.SettingsSurface();
        surface.FindControl<Border>("AppearanceContent")!.Child=appearance;
        surface.FindControl<Border>("SystemContent")!.Child=system;
        surface.FindControl<Border>("DataContent")!.Child=data;
        surface.FindControl<Border>("AboutContent")!.Child=about;
        surface.FindControl<ContentControl>("FileCategoryContent")!.Content = categoryPanel;
        var fileView = surface.FindControl<ComboBox>("SettingsFileView")!;
        fileView.SelectedIndex = profile.FileView?.Mode == "tabs" ? 1 : 0;
        var layer = surface.FindControl<ComboBox>("SettingsWindowLayer")!;
        layer.SelectedIndex = profile.Widgets.Any(w => w.Layer == WindowLayer.DesktopEmbedded) ? 0 : 1;
        var originalLayerIndex = layer.SelectedIndex;
        dialog = new Window
        {
            Title = "DeskPilot · 设置管理中心", Width = 1280, Height = 820, MinWidth = 900, MinHeight = 600,
            SystemDecorations = SystemDecorations.None, TransparencyLevelHint = [WindowTransparencyLevel.Transparent],
            Background = Brushes.Transparent, TransparencyBackgroundFallback = Brushes.Transparent,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = surface
        };
        WindowChrome.ClipRounded(surface.FindControl<Border>("SettingsFrame")!, 22);
        WindowChrome.EnableDragging(dialog, surface.FindControl<Grid>("SettingsHeader")!);
        var feedback = surface.FindControl<TextBlock>("SettingsFeedback")!;
        var apply = surface.FindControl<Button>("SettingsApply")!;
        var save = surface.FindControl<Button>("SettingsSave")!;
        void Preview()
        {
            dialog.RequestedThemeVariant = theme.SelectedIndex switch { 1 => ThemeVariant.Light, 2 => ThemeVariant.Default, _ => ThemeVariant.Dark };
            surface.FindControl<TextBlock>("PreviewWorkspaceName")!.Text = name.Text;
            surface.FindControl<TextBlock>("PreviewSummary")!.Text = $"{state.Zones.Length} 个全局分类 · {state.Memberships.Length} 项视觉映射";
            surface.FindControl<TextBlock>("LayerExplanation")!.Text = layer.SelectedIndex == 0
                ? "附着真实 Windows 桌面宿主。若 Explorer 或系统不支持，将显示原因并降级为普通悬浮。"
                : "以普通窗口显示，保留原生桌面图标；可逐个设置置顶、锁定与隐藏。";
        }
        var previewCategories = surface.FindControl<WrapPanel>("PreviewCategories")!;
        foreach (var zone in state.Zones.OrderBy(z => z.SortOrder))
            previewCategories.Children.Add(new Border { Classes = { "row" }, Width = 112, Margin = new Thickness(0, 0, 6, 6), Child = Ui.Stack(Ui.Text(zone.Name), Ui.Text($"{state.Memberships.Count(m => m.ZoneId == zone.Id)} 项", "muted")) });
        theme.SelectionChanged += (_, _) => Preview();
        name.TextChanged += (_, _) => Preview();
        layer.SelectionChanged += (_, _) => Preview();
        Preview();
        SettingsRuleEditor.Bind(context, dialog, surface, draft);
        var isSaving = false;
        async Task Commit(bool close)
        {
            if (isSaving) return;
            isSaving = true;
            var submittedLayerIndex = layer.SelectedIndex;
            surface.IsEnabled = false;
            apply.IsEnabled = save.IsEnabled = false;
            try
            {
            HotkeyBinding.Parse(hotkey.Text ?? "");
            var automated = auto.IsChecked == true;
            if (automated && !state.Document.AutoClassify && !await Dialogs.Confirm(context, "启用自动视觉分类", "每次刷新目录时自动应用已启用规则。只更新视觉归属，不改动原文件。", dialog))
                automated = false;
            await presenter.FlushAsync();
            var current = context.Service.State.Document.Profiles.FirstOrDefault(p => p.Id == profile.Id) ?? throw new InvalidOperationException("工作空间已不存在。");
            Task Persist() => context.Service.SaveSettingsAsync(current with
                {
                    Name = name.Text ?? "",
                    Theme = theme.SelectedIndex switch
                    {
                        1 => "light",
                        2 => "system",
                        _ => "dark"
                    },
                    Opacity = opacity.Value,
                    ZoneIds = categories.Where(pair => pair.Value.IsChecked == true).Select(pair => pair.Key)
                        .Concat(current.ZoneIds.Where(id => !categories.ContainsKey(id))).Distinct().ToArray(),
                    FileView = (current.FileView ?? new()) with { Mode = fileView.SelectedIndex == 1 ? "tabs" : "grouped" },
                    Widgets = current.Widgets.Select(w => w with { IsVisible = visibility.TryGetValue(w.Id, out var c) ? c.IsChecked == true : w.IsVisible, Layer = submittedLayerIndex == originalLayerIndex ? w.Layer : submittedLayerIndex == 0 ? WindowLayer.DesktopEmbedded : WindowLayer.Normal }).ToArray()
                }, startup.IsChecked == true, reminders.IsChecked == true, clock.IsChecked == true, motion.IsChecked == true, hotkey.Text ?? "", autoClassify: automated,
                   classificationRules: draft.RulesChanged ? draft.Rules.ToArray() : null, restoreMissingDefaultCategories: draft.RestoreMissingCategories);
            if (context.SystemPreferences is not null)
                await context.SystemPreferences.SaveAsync(hotkey.Text ?? "", startup.IsChecked == true, Persist);
            else
                await Persist();
            draft.Accept();
            originalLayerIndex = submittedLayerIndex;
            var savedProfile = context.Service.State.Document.Profiles.Single(p => p.Id == profile.Id);
            foreach (var restored in context.Service.State.Zones.Where(z => !categories.ContainsKey(z.Id)).OrderBy(z => z.SortOrder))
            {
                var check = new CheckBox { Content = restored.Name, IsChecked = savedProfile.ZoneIds.Contains(restored.Id), Margin = new Thickness(0, 0, 16, 8) };
                categories[restored.Id] = check;
                categoryPanel.Children.Add(check);
            }
            await context.Files.RefreshAsync();
            feedback.Text = "设置已保存。";
            if (close) dialog.Close();
            }
            catch (Exception ex) { feedback.Text = ex.Message; }
            finally { isSaving = false; surface.IsEnabled = true; apply.IsEnabled = save.IsEnabled = true; }
        }
        apply.Click += async (_, _) => await Commit(false);
        save.Click += async (_, _) => await Commit(true);
        surface.FindControl<Button>("SettingsCancel")!.Click += (_, _) => dialog.Close();
        surface.FindControl<Button>("SettingsClose")!.Click += (_, _) => dialog.Close();
        await context.ShowDialog(dialog);
    }
    private static async Task History(UiContext context, Window? owner)
    {
        var history = context.Service.State.Document.History.OrderByDescending(h => h.OccurredAt).ToArray();
        var text = new TextBox { IsReadOnly = true, AcceptsReturn = true, Text = history.Length == 0 ? "暂无完成历史。" : string.Join(Environment.NewLine, history.Select(h => $"{h.OccurredAt.LocalDateTime:yyyy-MM-dd HH:mm}  {(h.IsCompleted ? "完成" : "重新打开")}  {h.Title}")), TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var dialog = new Window { Title = "DeskPilot · 完成历史", Width = 700, Height = 600, Content = new Border { Padding = new Thickness(20), Child = text } };
        await context.ShowDialog(dialog, owner);
    }
}
