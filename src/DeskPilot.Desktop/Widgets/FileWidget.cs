using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.Platform.Storage;
using DeskPilot.Application.Services;
using DeskPilot.Core.Files;

namespace DeskPilot.Desktop.Widgets;

public sealed class FileWidget : UserControl
{
    public long RenderCount
    {
        get; private set;
    }
    private readonly UiContext _context;
    private readonly Guid? _fixedZone;
    private Guid? _zone;
    private bool _ungrouped;
    private string? _browsePath;
    private DisplayFile[]? _browseFiles;
    private readonly TextBox _search = Ui.Named(Ui.Input("搜索文件名称、路径或标签"), "FileSearch");
    private readonly ComboBox _type = new() { ItemsSource = new[] { "全部类型", "文件夹", "文档", "图像", "压缩包", "快捷方式" }, SelectedIndex = 0, MinWidth = 100 };
    private readonly ComboBox _tag = new() { MinWidth = 90 };
    private readonly ComboBox _sort = new() { ItemsSource = new[] { "名称", "最新修改", "类型", "自定义顺序" }, SelectedIndex = 0, MinWidth = 90 };
    private readonly WrapPanel _zones = new();
    private readonly WrapPanel _tiles = new() { Orientation = Orientation.Horizontal };
    private readonly TextBlock _status = Ui.Text("原始路径保持不变", "muted");
    private readonly TextBlock _breadcrumb = Ui.Text("", "muted");
    private int _limit = 150;
    private bool _applyingSort;
    private double _lastTileWidth = -1;
    public FileWidget(UiContext context, Guid? zoneId = null)
    {
        _context = context;
        _zone = _fixedZone = zoneId;
        var tools = Ui.Row(Ui.Text(zoneId.HasValue ? "文件分区" : "文件工作区", "heading"), Ui.Button("＋ 分区", () => context.Run(() => FileDialogs.EditZone(context)), "ghost"),
            Ui.Button("引用", () => context.Run(AddReferences), "ghost"), Ui.Button("刷新", () => context.Run(Refresh), "ghost"), Ui.Button("规则", () => context.Run(() => FileDialogs.Rules(context)), "ghost"), Ui.Button("分类预览", () => context.Run(() => FileDialogs.Preview(context)), "ghost"));
        var filters = Ui.Row(_type, _tag, _sort, Ui.Button("上一级", () => context.Run(GoUp), "ghost"));
        var top = Ui.Stack(tools, _zones, _search, filters, _breadcrumb);
        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 10 };
        root.Children.Add(top);
        var scroll = Ui.Scroll(_tiles);
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);
        Grid.SetRow(_status, 2);
        root.Children.Add(_status);
        Content = root;
        _search.TextChanged += (_, _) => { _limit = 150; RenderTiles(); };
        _type.SelectionChanged += (_, _) => RenderTiles();
        _tag.SelectionChanged += (_, _) => RenderTiles();
        _sort.SelectionChanged += async (_, _) =>
        {
            RenderTiles();
            if (_applyingSort || _zone is not Guid zid)
                return;
            var zone = context.Service.State.Zones.FirstOrDefault(z => z.Id == zid);
            if (zone is null)
                return;
            var options = context.Service.State.Document.ZoneOptions.FirstOrDefault(o => o.ZoneId == zid) ?? new DeskPilot.Core.Workspaces.ZoneOptions(zid);
            var sort = _sort.SelectedIndex switch
            {
                1 => "modified",
                2 => "type",
                3 => "custom",
                _ => "name"
            };
            if (options.Sort != sort)
                await context.Run(() => context.Service.SaveZoneAsync(zone, options with { Sort = sort }));
        };
        _tiles.SizeChanged += (_, _) => { var width = _tiles.Bounds.Width; if (Math.Abs(width - _lastTileWidth) < 1) return; _lastTileWidth = width; RenderTiles(); };
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, (_, e) => { e.DragEffects = (_zone.HasValue && (e.DataTransfer.TryGetFiles()?.Any() == true || e.DataTransfer.TryGetText()?.StartsWith("deskpilot:file:", StringComparison.Ordinal) == true)) ? DragDropEffects.Link : DragDropEffects.None; e.Handled = true; });
        AddHandler(DragDrop.DropEvent, async (_, e) => { if (_zone is Guid zone) { e.Handled = true; await context.Run(() => Drop(e, zone)); } });
        Render();
    }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _context.Service.Changed += Changed;
        _context.Files.Refreshed += Changed;
    }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _context.Service.Changed -= Changed;
        _context.Files.Refreshed -= Changed;
        base.OnDetachedFromVisualTree(e);
    }
    private void Changed(object? sender, EventArgs e) => Dispatcher.UIThread.Post(Render);
    private async Task Refresh()
    {
        if (_browsePath is not null)
            await Browse(_browsePath);
        else
            await _context.Files.RefreshAsync();
        Render();
    }
    private void Render()
    {
        var s = _context.Service.State;
        bool Visible(Guid id) => s.Zones.Any(z => z.Id == id && z.IsVisible) && s.ActiveProfile.Widgets.Any(w => w.ZoneId == id && w.IsVisible);
        if (!_fixedZone.HasValue && _zone is Guid selected && !Visible(selected))
        {
            _zone = null;
            _browseFiles = null;
            _browsePath = null;
        }
        _zones.Children.Clear();
        if (_zone is Guid sortZone)
        {
            _applyingSort = true;
            _sort.SelectedIndex = s.Document.ZoneOptions.FirstOrDefault(o => o.ZoneId == sortZone)?.Sort switch
            {
                "modified" => 1,
                "type" => 2,
                "custom" => 3,
                _ => 0
            };
            _applyingSort = false;
        }
        if (!_fixedZone.HasValue)
        {
            _zones.Children.Add(ZoneButton("全部", null));
            _zones.Children.Add(ZoneButton("未分区", null, true));
            foreach (var id in s.ActiveProfile.ZoneIds)
            {
                var zone = s.Zones.FirstOrDefault(z => z.Id == id);
                if (zone is null || !Visible(id))
                    continue;
                _zones.Children.Add(ZoneButton(zone.Name, zone.Id));
            }
            _zones.Children.Add(Ui.Button("管理分区", () => _context.Run(() => FileDialogs.ManageZones(_context)), "ghost"));
        }
        var currentTag = _tag.SelectedItem as string;
        var tags = new[] { "全部标签" }.Concat(s.Document.FileLabels.SelectMany(f => f.Tags).Distinct().Order()).ToArray();
        if (_tag.ItemsSource is not string[] prior || !prior.SequenceEqual(tags))
        {
            _tag.ItemsSource = tags;
            _tag.SelectedItem = tags.Contains(currentTag) ? currentTag : tags[0];
        }
        _breadcrumb.Text = _browsePath ?? (_zone is Guid zid ? s.Document.ZoneOptions.FirstOrDefault(o => o.ZoneId == zid)?.FolderPath ?? "视觉分区 · 拖拽文件只改变归属" : "桌面与已映射目录 · 双击打开原始位置");
        RenderTiles();
    }
    private Button ZoneButton(string name, Guid? zone, bool ungrouped = false)
    {
        var button = Ui.Action(name, () => { _zone = zone; _ungrouped = ungrouped; _browsePath = null; _browseFiles = null; _limit = 150; Render(); }, _zone == zone && _ungrouped == ungrouped ? "primary" : "ghost");
        button.Margin = new Thickness(0, 0, 5, 6);
        if (zone is Guid id)
        {
            DragDrop.SetAllowDrop(button, true);
            button.AddHandler(DragDrop.DragOverEvent, (_, e) => { e.DragEffects = DragDropEffects.Link; e.Handled = true; });
            button.AddHandler(DragDrop.DropEvent, async (_, e) => { e.Handled = true; await _context.Run(() => Drop(e, id)); });
            var edit = new MenuItem { Header = "编辑分区 / 文件夹映射" };
            edit.Click += async (_, _) => await _context.Run(() => FileDialogs.EditZone(_context, id));
            button.ContextMenu = new ContextMenu { ItemsSource = new[] { edit } };
        }
        return button;
    }
    private async Task Drop(DragEventArgs e, Guid zone)
    {
        var paths = e.DataTransfer.TryGetFiles()?.Select(f => f.TryGetLocalPath()).OfType<string>().ToArray() ?? [];
        var text = e.DataTransfer.TryGetText();
        if (text?.StartsWith("deskpilot:file:", StringComparison.Ordinal) == true)
            paths = [text[15..]];
        if (paths.Length == 0)
            return;
        await _context.Service.AssignFilesAsync(paths, zone);
        await _context.Files.RefreshAsync();
        _context.Report("已更新视觉分区，原始文件位置未改变。");
    }
    private void RenderTiles()
    {
        RenderCount++;
        var state = _context.Service.State;
        var members = state.Memberships.Where(m => state.ActiveProfile.ZoneIds.Contains(m.ZoneId)).ToDictionary(m => m.FilePath, m => m.ZoneId);
        var files = (_browseFiles ?? _context.Files.Files).Select(f => members.TryGetValue(f.Entry.Path, out var zid) ? f with { ZoneId = zid } : f);
        files = files.Where(f => f.ZoneId is not Guid id || (state.Zones.Any(z => z.Id == id && z.IsVisible) && state.ActiveProfile.Widgets.Any(w => w.ZoneId == id && w.IsVisible)));
        if (_browseFiles is null)
        {
            if (_zone.HasValue)
                files = files.Where(f => f.ZoneId == _zone);
            else if (_ungrouped)
                files = files.Where(f => f.ZoneId is null);
        }
        var query = (_search.Text ?? "").Trim();
        var tag = _tag.SelectedIndex > 0 ? _tag.SelectedItem as string : null;
        files = files.Where(f => FileWorkspaceService.MatchesType(f.Entry, _type.SelectedItem as string ?? "") && (tag is null || f.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase)) &&
            (query.Length == 0 || f.Entry.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || f.Entry.Path.Value.Contains(query, StringComparison.OrdinalIgnoreCase) || f.Tags.Any(t => t.Contains(query, StringComparison.OrdinalIgnoreCase))));
        files = _sort.SelectedIndex switch
        {
            1 => files.OrderByDescending(f => f.Entry.LastModifiedAt),
            2 => files.OrderBy(f => Path.GetExtension(f.Entry.Name)).ThenBy(f => f.Entry.Name),
            3 => files.OrderBy(f => state.Memberships.FirstOrDefault(m => m.FilePath == f.Entry.Path)?.X ?? double.MaxValue).ThenBy(f => f.Entry.Name),
            _ => files.OrderBy(f => f.Entry.Kind != FileSystemEntryKind.Directory).ThenBy(f => f.Entry.Name, StringComparer.CurrentCultureIgnoreCase)
        };
        var filtered = files.ToArray();
        _tiles.Children.Clear();
        var width = _tiles.Bounds.Width;
        var desired = _zone is Guid zoneId ? state.Document.ZoneOptions.FirstOrDefault(o => o.ZoneId == zoneId)?.Columns ?? 3 : 3;
        var columns = Math.Clamp((int)(width / 185), 1, desired);
        var tileWidth = Math.Max(150, (Math.Max(width, 180) - columns * 10) / columns);
        foreach (var file in filtered.Take(_limit))
        {
            var title = Ui.Text(file.Entry.Name);
            title.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis;
            title.MaxLines = 2;
            title.MaxWidth = tileWidth - 68;
            var subtitle = file.IsAvailable ? file.Entry.Kind == FileSystemEntryKind.Directory ? "原始文件夹" : FormatSize(file.Entry.SizeBytes) : "路径当前不可用";
            if (file.Tags.Length > 0)
                subtitle += " · " + string.Join(' ', file.Tags.Select(t => "#" + t));
            var label = Ui.Stack(title, Ui.Text(subtitle, "muted"));
            var content = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 9 };
            content.Children.Add(new ShellImage(_context, file.Entry.Path.Value));
            Grid.SetColumn(label, 1);
            content.Children.Add(label);
            var button = Ui.Action("", () => _context.Report(file.Entry.Path.Value), "file");
            button.Content = content;
            button.Width = tileWidth;
            button.MinHeight = 72;
            button.Margin = new Thickness(0, 0, 8, 8);
            button.Opacity = file.IsAvailable ? 1 : 0.55;
            ToolTip.SetTip(button, file.Entry.Path.Value + (file.IsAvailable ? "" : "\n原始路径当前不可用，映射仍保留"));
            button.DoubleTapped += async (_, e) => { e.Handled = true; await _context.Run(() => Open(file)); };
            DragSupport.Enable(button, () => "deskpilot:file:" + file.Entry.Path.Value);
            if (_zone is Guid orderZone && _browseFiles is null)
            {
                DragDrop.SetAllowDrop(button, true);
                button.AddHandler(DragDrop.DragOverEvent, (_, e) => { if(e.DataTransfer.TryGetText()?.StartsWith("deskpilot:file:", StringComparison.Ordinal) == true) { e.DragEffects = DragDropEffects.Link; e.Handled = true; } });
                button.AddHandler(DragDrop.DropEvent, async (_, e) =>
                {
                    if(e.DataTransfer.TryGetText() is not string text || !text.StartsWith("deskpilot:file:", StringComparison.Ordinal)) return;
                    e.Handled = true;
                    await _context.Run(async () =>
                    {
                        var moved = NormalizedPath.From(text[15..]);
                        if (moved == file.Entry.Path) return;
                        var order = filtered.Select(f => f.Entry.Path).Where(p => p != moved).ToList();
                        order.Insert(Math.Max(0, order.IndexOf(file.Entry.Path)), moved);
                        await _context.Service.ArrangeFilesAsync(orderZone, order.Select(p => p.Value));
                        await _context.Files.RefreshAsync();
                    });
                });
            }
            button.ContextMenu = BuildFileMenu(file);
            _tiles.Children.Add(button);
        }
        if (filtered.Length == 0)
            _tiles.Children.Add(Ui.Text("这里还没有匹配的文件。选择分区后拖入文件，或映射原始文件夹。", "muted"));
        if (filtered.Length > _limit)
            _tiles.Children.Add(Ui.Action("加载更多", () => { _limit += 150; RenderTiles(); }));
        _status.Text = $"{filtered.Length} 项 · 仅保存路径引用" + (_context.Files.Warnings.Length > 0 ? $" · {_context.Files.Warnings.Length} 个目录读取提示" : "");
        ToolTip.SetTip(_status, string.Join(Environment.NewLine, _context.Files.Warnings));
    }
    private ContextMenu BuildFileMenu(DisplayFile file)
    {
        MenuItem Item(string title, Func<Task> action)
        {
            var m = new MenuItem { Header = title };
            m.Click += async (_, _) => await _context.Run(action);
            return m;
        }
        var move = new MenuItem { Header = "视觉归属" };
        move.ItemsSource = _context.Service.State.Zones.Where(z => _context.Service.State.ActiveProfile.ZoneIds.Contains(z.Id)).Select(z => Item(z.Name, async () => { await _context.Service.AssignFilesAsync([file.Entry.Path.Value], z.Id); await _context.Files.RefreshAsync(); })).ToArray();
        var browse = Item("在分区内浏览文件夹", () => Browse(file.Entry.Path.Value));
        browse.IsVisible = file.Entry.Kind == FileSystemEntryKind.Directory;
        return new ContextMenu
        {
            ItemsSource = new Control[]{Item("打开原始文件",()=>_context.Catalog.OpenAsync(file.Entry.Path.Value)),
            Item("在资源管理器中显示",()=>_context.Catalog.RevealAsync(file.Entry.Path.Value)),
            Item("复制路径",async()=>{if(TopLevel.GetTopLevel(this)?.Clipboard is{} clipboard)await clipboard.SetTextAsync(file.Entry.Path.Value);}),
            Item("编辑标签",async()=>{var tags=await Dialogs.Prompt(_context,"文件标签","用逗号分隔",string.Join(", ",file.Tags));if(tags is not null){await _context.Service.SetFileLabelsAsync(file.Entry.Path.Value,tags.Split([',','，'],StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries));await _context.Files.RefreshAsync();}}),
            move,Item("移除分区映射",async()=>{await _context.Service.RemoveMembershipAsync(file.Entry.Path.Value);await _context.Files.RefreshAsync();}),
            browse}
        };
    }
    private Task Open(DisplayFile file)
    {
        var portal = _zone.HasValue && _context.Service.State.Document.ZoneOptions.Any(o => o.ZoneId == _zone && o.FolderPath is not null);
        return file.Entry.Kind == FileSystemEntryKind.Directory && (_browsePath is not null || portal) ? Browse(file.Entry.Path.Value) : _context.Catalog.OpenAsync(file.Entry.Path.Value);
    }
    private async Task Browse(string path)
    {
        var result = await _context.Catalog.EnumerateAsync(path);
        _browsePath = path;
        _browseFiles = result.Entries.Select(e => new DisplayFile(e, _zone, true, [])).ToArray();
        Render();
        if (result.Warnings.Length > 0)
            _context.Report(string.Join("; ", result.Warnings));
    }
    private Task GoUp()
    {
        if (_browsePath is null)
            return Task.CompletedTask;
        var root = _zone is Guid id ? _context.Service.State.Document.ZoneOptions.FirstOrDefault(o => o.ZoneId == id)?.FolderPath : null;
        if (root is not null && NormalizedPath.From(root) == NormalizedPath.From(_browsePath))
        {
            _browsePath = null;
            _browseFiles = null;
            Render();
            return Task.CompletedTask;
        }
        var parent = Directory.GetParent(_browsePath)?.FullName;
        return parent is null ? Task.CompletedTask : Browse(parent);
    }
    private async Task AddReferences()
    {
        var owner = TopLevel.GetTopLevel(this) as Window;
        if (owner is null)
            return;
        var zones = _context.Service.State.Zones.Where(z => _context.Service.State.ActiveProfile.ZoneIds.Contains(z.Id)).ToArray();
        if (zones.Length == 0)
        {
            await FileDialogs.EditZone(_context);
            return;
        }
        Guid? target = _zone;
        if (!target.HasValue)
        {
            var select = new ComboBox { ItemsSource = zones.Select(z => z.Name).ToArray(), SelectedIndex = 0 };
            var choose = Dialogs.Form("选择视觉分区", select, () => { target = zones[select.SelectedIndex].Id; return Task.CompletedTask; }, out _);
            choose.Height = 260;
            await _context.ShowDialog(choose, owner);
            if (!target.HasValue)
                return;
        }
        var selected = await owner.StorageProvider.OpenFilePickerAsync(new()
        {
            Title = "引用文件（不会移动原文件）",
            AllowMultiple = true
        });
        var paths = selected.Select(f => f.TryGetLocalPath()).OfType<string>().ToArray();
        if (paths.Length > 0)
        {
            await _context.Service.AssignFilesAsync(paths, target.Value);
            await _context.Files.RefreshAsync();
        }
    }
    private static string FormatSize(long? size) => size switch { null => "文件", < 1024 => $"{size} B", < 1048576 => $"{size / 1024d:0.#} KB", _ => $"{size / 1048576d:0.#} MB" };
}
