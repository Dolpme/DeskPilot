using Avalonia;
using Avalonia.Controls;
using DeskPilot.Core.Workspaces;
using DeskPilot.Windows;
using Avalonia.Platform.Storage;

namespace DeskPilot.Desktop;

internal static class SettingsDialog
{
    public static async Task Open(UiContext context, WorkspacePresenter presenter)
    {
        await presenter.FlushAsync();
        var state = context.Service.State;
        var profile = state.ActiveProfile;
        var name = Ui.Input("工作空间名称", profile.Name);
        var theme = new ComboBox { ItemsSource = new[] { "暖色深色", "暖色浅色", "跟随系统" }, SelectedIndex = profile.Theme switch { "light" => 1, "system" => 2, _ => 0 } };
        var opacity = new Slider { Minimum = 0.35, Maximum = 1, Value = profile.Opacity };
        var opacityLabel = Ui.Text($"{profile.Opacity:P0}", "muted");
        opacity.PropertyChanged += (_, e) => { if (e.Property == Slider.ValueProperty) opacityLabel.Text = $"{opacity.Value:P0}"; };
        var clock = new CheckBox { Content = "显示时间和日期", IsChecked = state.Document.ShowClock };
        var motion = new CheckBox { Content = "减少动画", IsChecked = state.Document.ReducedMotion };
        var auto = new CheckBox { Content = "自动应用当前工作空间的视觉分类规则", IsChecked = profile.AutoClassify };
        var startup = new CheckBox { Content = "登录 Windows 后在后台启动", IsChecked = state.Document.StartupEnabled };
        var reminders = new CheckBox { Content = "启用本地任务提醒", IsChecked = state.Document.RemindersEnabled };
        var hotkey = Ui.Input("例如 Ctrl+Alt+Space", state.Document.Hotkey);
        var widgets = new StackPanel { Spacing = 6 };
        var visibility = new Dictionary<Guid, CheckBox>();
        foreach (var widget in profile.Widgets)
        {
            var check = new CheckBox { Content = WidgetFactory.Title(context, widget), IsChecked = widget.IsVisible };
            visibility[widget.Id] = check;
            widgets.Children.Add(check);
        }
        Window? dialog = null;
        var appearance = Ui.Stack(Ui.Label("当前工作空间", name), Ui.Label("主题", theme), Ui.Label("整合窗口透明度", opacity), opacityLabel, clock, motion, auto, Ui.Text("自动分类仅更新视觉归属，手动归属仍优先。", "muted"), Ui.Text("显示的组件", "heading"), widgets,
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
            Ui.Button("恢复完整备份", () => context.Run(async () => { var path = await OpenPath("选择 DeskPilot 备份数据库"); if (path is not null && await Dialogs.Confirm(context, "恢复完整数据", "恢复会替换当前任务、便签、分区和布局。操作前会在数据目录保留恢复前副本。", dialog)) { await presenter.FlushAsync(); await context.Service.RestoreAsync(path); await context.Files.RefreshAsync(); dialog?.Close(); context.Report("备份恢复完成。恢复前副本已保留。 "); } })),
            Ui.Button("导出配置", () => context.Run(async () => { var path = await SavePath(true); if (path is not null) { await context.Service.ExportConfigurationAsync(path); context.Report("配置已导出：" + path); } })),
            Ui.Button("导入配置", () => context.Run(async () => { var path = await OpenPath("选择 DeskPilot 配置 JSON"); if (path is not null && await Dialogs.Confirm(context, "导入配置", "应用外观、组件、分区、规则和快捷入口配置。任务和便签正文会保留。", dialog)) { await presenter.FlushAsync(); await context.Service.ImportConfigurationAsync(path); await context.Files.RefreshAsync(); dialog?.Close(); context.Report("配置已导入。 "); } })),
            Ui.Text("备份和导出不会静默覆盖已有文件，请使用新的文件名。数据库升级和恢复前副本保存在数据目录。备份包含个人任务和便签，请妥善保管。", "muted"));
        var about = Ui.Stack(Ui.Text("DeskPilot 1.0", "heading"), Ui.Text("Windows 个人桌面工作台。两种呈现，共享一份本地数据。"), Ui.Text("文件整理只保存视觉归属。删除分区或移除引用不会删除原文件。"), Ui.Text("底层窗口使用公开 Win32 z-order API，效果是位于普通窗口之后；并非嵌入壁纸与桌面图标之间。", "muted"), Ui.Text("未配置签名证书。项目许可证待用户选择；随附第三方依赖声明。", "muted"));
        var tabs = new TabControl { ItemsSource = new[] { new TabItem { Header = "外观与组件", Content = Ui.Scroll(appearance) }, new TabItem { Header = "提醒与系统", Content = Ui.Scroll(system) }, new TabItem { Header = "数据", Content = Ui.Scroll(data) }, new TabItem { Header = "关于", Content = Ui.Scroll(about) } } };
        dialog = Dialogs.Form("设置 · " + profile.Name, tabs, async () =>
        {
            HotkeyBinding.Parse(hotkey.Text ?? "");
            var automated = auto.IsChecked == true;
            if (automated && !profile.AutoClassify && !await Dialogs.Confirm(context, "启用自动视觉分类", "每次刷新目录时自动应用已启用规则。只更新视觉归属，不改动原文件。", dialog))
                automated = false;
            var current = context.Service.State.Document.Profiles.FirstOrDefault(p => p.Id == profile.Id) ?? throw new InvalidOperationException("工作空间已不存在。");
            var oldStartup = context.Service.State.Document.StartupEnabled;
            try
            {
                if (context.Platform is not null)
                {
                    if (!context.Platform.RegisterHotkey(hotkey.Text ?? ""))
                        throw new ArgumentException(context.Platform.HotkeyError);
                    if (oldStartup != (startup.IsChecked == true))
                        WindowsHost.SetStartup(startup.IsChecked == true, Environment.ProcessPath ?? throw new InvalidOperationException("Executable path unavailable."));
                }
                await context.Service.SaveSettingsAsync(current with
                {
                    Name = name.Text ?? "",
                    Theme = theme.SelectedIndex switch
                    {
                        1 => "light",
                        2 => "system",
                        _ => "dark"
                    },
                    Opacity = opacity.Value,
                    AutoClassify = automated,
                    Widgets = current.Widgets.Select(w => visibility.TryGetValue(w.Id, out var c) ? w with { IsVisible = c.IsChecked == true } : w).ToArray()
                }, startup.IsChecked == true, reminders.IsChecked == true, clock.IsChecked == true, motion.IsChecked == true, hotkey.Text ?? "");
            }
            catch { if (context.Platform is not null) { WindowsHost.SetStartup(oldStartup, Environment.ProcessPath!); context.Platform.RegisterHotkey(state.Document.Hotkey); } throw; }
            await context.Files.RefreshAsync();
        }, out _);
        dialog.Width = 720;
        dialog.Height = 780;
        tabs.MinHeight = 520;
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
