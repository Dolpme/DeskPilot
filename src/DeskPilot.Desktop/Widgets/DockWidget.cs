using DeskPilot.Application.Services;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using DeskPilot.Core.Workspaces;
using Avalonia.Platform.Storage;

namespace DeskPilot.Desktop.Widgets;

public sealed class DockWidget : UserControl, ICollapsedSummarySource
{
    public string CollapsedSummary => _context.Service.State.Document.Launchers.Length == 0
        ? "尚未添加快捷入口" : $"{_context.Service.State.Document.Launchers.Length} 个快捷入口";
    public event EventHandler? SummaryChanged;
    private readonly UiContext _context;
    private readonly StackPanel _items;
    private Launcher[]? _last;
    public DockWidget(UiContext context)
    {
        _context = context;
        var surface=new DeskPilot.Desktop.Views.DockSurface(); Content=surface;
        _items=surface.FindControl<StackPanel>("DockItems")!;
        surface.FindControl<Button>("DockAdd")!.Click+=async(_,_)=>await context.Run(()=>EditLauncher(context));
        Render();
    }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _context.Service.ChangedDetailed += Changed;
    }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _context.Service.ChangedDetailed -= Changed;
        base.OnDetachedFromVisualTree(e);
    }
    private void Changed(object? sender, WorkbenchChangedEventArgs e) { if (e.Includes(WorkbenchArea.Dock)) Dispatcher.UIThread.Post(Render); }
    private void Render()
    {
        var launchers = _context.Service.State.Document.Launchers;
        if (ReferenceEquals(_last, launchers))
            return;
        _last = launchers;
        _items.Children.Clear();
        foreach (var launcher in launchers)
        {
            var label = Ui.Text(launcher.Name, "muted", 13);
            label.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis;
            label.MaxWidth = 80;
            label.MaxLines = 1;
            var button = Ui.Button("", () => _context.Run(() => _context.Catalog.OpenAsync(launcher.Target)), "ghost");
            var icon = new ShellImage(_context, launcher.IconPath ?? launcher.Target, launcher.IconPath is not null) { Width = 28, Height = 28 };
            button.Content = new StackPanel { Spacing = 3, HorizontalAlignment = HorizontalAlignment.Center, Children = { icon, label } };
            Avalonia.Automation.AutomationProperties.SetName(button, launcher.Name);
            button.Margin = new Thickness(2);
            button.Padding = new Thickness(8, 4);
            ToolTip.SetTip(button, launcher.Name + "\n" + launcher.Target);
            DragSupport.Enable(button, () => "deskpilot:launcher:" + launcher.Id);
            DragDrop.SetAllowDrop(button, true);
            button.AddHandler(DragDrop.DragOverEvent, (_, e) => { e.DragEffects = e.DataTransfer.TryGetText()?.StartsWith("deskpilot:launcher:", StringComparison.Ordinal) == true ? DragDropEffects.Link : DragDropEffects.None; e.Handled = true; });
            button.AddHandler(DragDrop.DropEvent, async (_, e) => { var text = e.DataTransfer.TryGetText(); if (text?.StartsWith("deskpilot:launcher:", StringComparison.Ordinal) == true && Guid.TryParse(text[19..], out var id)) { e.Handled = true; await _context.Run(() => _context.Service.ReorderLauncherAsync(id, Array.FindIndex(launchers, l => l.Id == launcher.Id))); } });
            var menu = new ContextMenu();
            var edit = new MenuItem { Header = "编辑名称、目标和图标" };
            edit.Click += async (_, _) => await _context.Run(() => EditLauncher(_context, launcher));
            var remove = new MenuItem { Header = "移除快捷入口" };
            remove.Click += async (_, _) => await _context.Run(() => _context.Service.DeleteLauncherAsync(launcher.Id));
            menu.ItemsSource = new[] { edit, remove };
            button.ContextMenu = menu;
            _items.Children.Add(button);
        }
        if (launchers.Length == 0)
            _items.Children.Add(Ui.Text("添加常用软件、文件或网址。", "muted"));
        SummaryChanged?.Invoke(this, EventArgs.Empty);
    }
    internal static async Task EditLauncher(UiContext context, Launcher? launcher = null)
    {
        var name = Ui.Input("显示名称", launcher?.Name);
        var target = Ui.Input("绝对路径或 https:// 地址", launcher?.Target);
        var icon = Ui.Input("自定义图标路径（可选）", launcher?.IconPath);
        Window? dialog = null;
        async Task Choose(bool folder, bool forIcon = false)
        {
            if (dialog is null)
                return;
            string? path = null;
            if (folder)
            {
                var selected = await dialog.StorageProvider.OpenFolderPickerAsync(new()
                {
                    Title = "选择原始目录",
                    AllowMultiple = false
                });
                path = selected.FirstOrDefault()?.TryGetLocalPath();
            }
            else
            {
                var selected = await dialog.StorageProvider.OpenFilePickerAsync(new()
                {
                    Title = forIcon ? "选择自定义图标" : "选择软件或文件",
                    AllowMultiple = false
                });
                path = selected.FirstOrDefault()?.TryGetLocalPath();
            }
            if (path is null)
                return;
            if (forIcon)
                icon.Text = path;
            else
            {
                target.Text = path;
                if (string.IsNullOrWhiteSpace(name.Text))
                    name.Text = Path.GetFileNameWithoutExtension(path);
            }
        }
        var fields = Ui.Stack(Ui.Label("名称", name), Ui.Label("启动目标", target), Ui.Row(Ui.Button("选择文件 / 软件", () => context.Run(() => Choose(false))), Ui.Button("选择文件夹", () => context.Run(() => Choose(true)))), Ui.Label("图标", icon), Ui.Button("选择图标", () => context.Run(() => Choose(false, true))), Ui.Text("快捷入口只引用原路径。移除入口不会删除原始文件。", "muted"));
        dialog = Dialogs.Form(launcher is null ? "新增快捷入口" : "编辑快捷入口", fields, () => context.Service.SaveLauncherAsync(new(launcher?.Id ?? Guid.NewGuid(), name.Text ?? "", target.Text ?? "", string.IsNullOrWhiteSpace(icon.Text) ? null : icon.Text)), out _);
        dialog.Height = 540;
        await context.ShowDialog(dialog);
    }
}
