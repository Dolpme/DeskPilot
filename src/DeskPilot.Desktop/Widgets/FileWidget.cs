using Avalonia.Markup.Xaml;
using DeskPilot.Desktop.Controls;
using DeskPilot.Desktop.ViewModels;
using DeskPilot.Core.Workspaces;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.Platform.Storage;
using DeskPilot.Application.Services;
using DeskPilot.Core.Files;

namespace DeskPilot.Desktop.Widgets;

public sealed partial class FileWidget : UserControl, IFlushable, ICollapsedSummarySource
{
    public string CollapsedSummary => (_activeCategory.Text ?? "文件") + " · " + (_status.Text ?? "正在读取");
    public event EventHandler? SummaryChanged;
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
    private readonly TextBox _search;
    private readonly Button _clearFilters;
    private readonly ComboBox _presentation;
    private readonly Grid _fileLayout;
    private readonly Border _categoryRail;
    private readonly Grid _rowsArea;
    private readonly TextBlock _activeCategory;
    private readonly Expander _tools;
    private readonly ToggleButton _compactTools;
    private bool? _compact;
    private readonly FileWorkspaceViewModel _viewModel = new();
    private bool _restoringView;
    private readonly Guid _profileId;
    private FileViewState? _pendingView;
    private readonly SemaphoreSlim _flushGate = new(1, 1);
    private readonly DispatcherTimer _viewSaveTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private readonly ComboBox _type = new() { ItemsSource = new[] { "全部类型", "文件夹", "文档", "图像", "压缩包", "快捷方式" }, SelectedIndex = 0, MinWidth = 100 };
    private readonly ComboBox _tag = new() { MinWidth = 90 };
    private readonly ComboBox _sort = new() { ItemsSource = new[] { "名称", "最新修改", "类型", "自定义顺序" }, SelectedIndex = 0, MinWidth = 90 };
    private readonly StackPanel _zones;
    private readonly WrapPanel _tiles;
    private readonly ScrollViewer _results;
    private readonly TextBlock _status;
    private readonly TextBlock _breadcrumb;
    private int _limit = 150;
    private bool _applyingSort;
    internal void FocusSearch()
    {
        _search.BringIntoView();
        _search.Focus();
        _search.SelectAll();
    }
    public FileWidget(UiContext context, Guid? zoneId = null)
    {
        _context = context;
        _profileId = context.Service.State.Document.ActiveProfileId;
        _viewSaveTimer.Tick += async (_, _) => await context.Run(FlushAsync);
        _zone = _fixedZone = zoneId;
        var surface = new DeskPilot.Desktop.Views.FileWorkspaceSurface();
        Content = surface;
        DataContext = _viewModel;
        _search = surface.FindControl<TextBox>("FileSearch")!;
        ToolTip.SetTip(_search, "Ctrl+F 搜索；↓ 选择首个可见结果；文件获得焦点后 Enter 打开");
        _clearFilters = surface.FindControl<Button>("FileClearFilters")!;
        _clearFilters.Click += (_, _) => ClearFilters();
        _presentation = surface.FindControl<ComboBox>("PresentationMode")!;
        _tools = surface.FindControl<Expander>("FileTools")!;
        _compactTools = surface.FindControl<ToggleButton>("CompactFileTools")!;
        _compactTools.IsCheckedChanged += (_, _) => _tools.IsExpanded = _compactTools.IsChecked == true;
        _tools.PropertyChanged += (_, e) =>
        {
            if (e.Property != Expander.IsExpandedProperty) return;
            _compactTools.IsChecked = _tools.IsExpanded;
            UpdateToolsVisibility();
        };
        _zones = surface.FindControl<StackPanel>("CategoryNavigation")!;
        var categoryScroll = surface.FindControl<ScrollViewer>("CategoryScroll")!;
        var previousCategory = surface.FindControl<Button>("PreviousCategory")!;
        var nextCategory = surface.FindControl<Button>("NextCategory")!;
        void UpdateCategoryControls()
        {
            previousCategory.IsEnabled = categoryScroll.Offset.X > 0.5;
            nextCategory.IsEnabled = categoryScroll.Offset.X + categoryScroll.Viewport.Width < categoryScroll.Extent.Width - 0.5;
        }
        previousCategory.Click += (_, _) => categoryScroll.Offset = new Vector(Math.Max(0, categoryScroll.Offset.X - Math.Max(120, categoryScroll.Viewport.Width * 0.65)), 0);
        nextCategory.Click += (_, _) => categoryScroll.Offset = new Vector(categoryScroll.Offset.X + Math.Max(120, categoryScroll.Viewport.Width * 0.65), 0);
        categoryScroll.ScrollChanged += (_, _) => UpdateCategoryControls();
        categoryScroll.SizeChanged += (_, _) => UpdateCategoryControls();
        _fileLayout = surface.FindControl<Grid>("FileContentLayout")!;
        _categoryRail = surface.FindControl<Border>("CategorySidebar")!;
        _rowsArea = surface.FindControl<Grid>("FileRowsArea")!;
        _activeCategory = surface.FindControl<TextBlock>("ActiveCategoryLabel")!;
        _tiles = surface.FindControl<WrapPanel>("FileGroups")!;
        _results = surface.FindControl<ScrollViewer>("FileResultsScroll")!;
        _results.SizeChanged += (_, e) => { if (e.WidthChanged) ArrangeGroups(); };
        _status = surface.FindControl<TextBlock>("FileStatus")!;
        _breadcrumb = surface.FindControl<TextBlock>("FileBreadcrumb")!;
        _search.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Down || e.KeyModifiers != KeyModifiers.None) return;
            // Apply the latest text before moving focus, even if TextChanged is still queued.
            RenderTiles();
            UpdateLayout();
            var first = _tiles.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Classes.Contains("file") && b.IsEffectivelyVisible);
            if (first is null) return;
            first.BringIntoView();
            e.Handled = first.Focus();
        };
        SizeChanged += (_, _) =>
        {
            var compact=Bounds.Width < 560 || Bounds.Height < 520;
            if (_compact == compact) return;
            _compact=compact;
            UpdateNavigation();
        };
        var commands = surface.FindControl<WrapPanel>("FileCommands")!;
        foreach (var button in new[] { Ui.Button("＋ 分类", () => context.Run(() => FileDialogs.EditZone(context)), "ghost"), Ui.Button("引用文件", () => context.Run(AddReferences), "ghost"), Ui.Button("刷新", () => context.Run(RefreshAsync), "ghost"), Ui.Button("管理分类", () => context.Run(() => FileDialogs.ManageZones(context)), "ghost"), Ui.Button("分类规则", () => context.Run(() => FileDialogs.Rules(context)), "ghost"), Ui.Button("分类预览", () => context.Run(() => FileDialogs.Preview(context)), "ghost"), Ui.Button("浏览映射目录", () => context.Run(async () => { var folder = context.Service.State.Document.ZoneOptions.FirstOrDefault(o => o.ZoneId == _zone)?.FolderPath; if (folder is not null) await Browse(folder); else context.Report("请先选择已映射文件夹的分类。"); }), "ghost") }) commands.Children.Add(button);
        var filters = surface.FindControl<WrapPanel>("FileFilters")!;
        foreach (var control in new Control[] { _type, _tag, _sort, Ui.Button("上一级", () => context.Run(GoUp), "ghost") }) filters.Children.Add(control);
        _presentation.SelectionChanged += (_, _) => { UpdateNavigation(); if (!_restoringView) { Render(); QueueSaveView(); } };
        RestoreView();
        _search.TextChanged += (_, _) => FiltersChanged();
        _type.SelectionChanged += (_, _) => FiltersChanged();
        _tag.SelectionChanged += (_, _) => FiltersChanged();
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
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, (_, e) => { e.DragEffects = (_zone.HasValue && (e.DataTransfer.TryGetFiles()?.Any() == true || e.DataTransfer.TryGetText()?.StartsWith("deskpilot:file:", StringComparison.Ordinal) == true)) ? DragDropEffects.Link : DragDropEffects.None; e.Handled = true; });
        AddHandler(DragDrop.DropEvent, async (_, e) => { if (_zone is Guid zone) { e.Handled = true; await context.Run(() => Drop(e, zone)); } });
        Render();
    }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _context.Service.ChangedDetailed += ServiceChanged;
        _context.Files.Refreshed += Changed;
        _context.Files.RefreshStateChanged += LoadingChanged;
        _viewModel.IsLoading=_context.Files.IsRefreshing;
    }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _context.Service.ChangedDetailed -= ServiceChanged;
        _context.Files.Refreshed -= Changed;
        _context.Files.RefreshStateChanged -= LoadingChanged;
        _viewSaveTimer.Stop();
        base.OnDetachedFromVisualTree(e);
    }
    private void Changed(object? sender, EventArgs e) => Dispatcher.UIThread.Post(Render);
    private void LoadingChanged(object? sender,EventArgs e)=>Dispatcher.UIThread.Post(()=>_viewModel.IsLoading=_context.Files.IsRefreshing);
    private void ServiceChanged(object? sender, WorkbenchChangedEventArgs e) { if(e.Includes(WorkbenchArea.Files)) Dispatcher.UIThread.Post(() => { RestoreView(); Render(); }); }
    internal async Task RefreshAsync()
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
        bool Visible(Guid id) => FileWorkspaceViewModel.IsVisible(s, id);
        if (!_fixedZone.HasValue && _zone is Guid selected && !Visible(selected))
        {
            _zone = null;
            _browseFiles = null;
            _browsePath = null;
        }
        if (_zone is Guid sortZone)
        {
            _applyingSort = true;
            try
            {
                _sort.SelectedIndex = s.Document.ZoneOptions.FirstOrDefault(o => o.ZoneId == sortZone)?.Sort switch
                {
                    "modified" => 1,
                    "type" => 2,
                    "custom" => 3,
                    _ => 0
                };
            }
            finally { _applyingSort = false; }
        }
        _zones.Children.Clear();
        if (!_fixedZone.HasValue)
        {
            _zones.Children.Add(ZoneButton("全部", null));
            // Empty categories remain reachable as drop targets and folder-mapping entry points.
            foreach (var zone in FileWorkspaceViewModel.VisibleZones(s))
                _zones.Children.Add(ZoneButton(zone.Name, zone.Id));
            if (_ungrouped || _context.Files.Files.Any(f => f.ZoneId is null))
                _zones.Children.Add(ZoneButton("尚未归类", null, true));
        }
        var currentTag = _viewModel.View.Tag ?? _tag.SelectedItem as string;
        var tags = new[] { "全部标签" }.Concat(s.Document.FileLabels.SelectMany(f => f.Tags).Distinct().Order()).ToArray();
        if (_tag.ItemsSource is not string[] prior || !prior.SequenceEqual(tags))
        {
            _restoringView = true;
            _tag.ItemsSource = tags;
            _tag.SelectedItem = tags.Contains(currentTag) ? currentTag : tags[0];
            _restoringView = false;
        }
        UpdateNavigation();
        _activeCategory.Text = _browsePath is not null ? Path.GetFileName(_browsePath.TrimEnd(Path.DirectorySeparatorChar)) : _zone is Guid active ? s.Zones.FirstOrDefault(z => z.Id == active)?.Name ?? "分类文件" : _ungrouped ? "尚未归类" : "全部文件";
        _breadcrumb.Text = _browsePath ?? (_zone is Guid zid ? s.Document.ZoneOptions.FirstOrDefault(o => o.ZoneId == zid)?.FolderPath ?? "视觉分区 · 拖拽文件只改变归属" : "桌面与已映射目录 · 双击打开文件或浏览文件夹");
        RenderTiles();
    }
    private Button ZoneButton(string name, Guid? zone, bool ungrouped = false)
    {
        var visible = _viewModel.Filter(_context.Service.State, _context.Files.Files, zone, ungrouped, "", "全部类型", null);
        var selected = _zone == zone && _ungrouped == ungrouped;
        var button = Ui.Action("", () => { _zone = zone; _ungrouped = ungrouped; _browseFiles = null; _browsePath = null; _limit = 150; QueueSaveView(); Render(); }, "categoryKey");
        if (selected) button.Classes.Add("active");
        button.Tag = zone.HasValue ? zone.Value : ungrouped ? "unassigned" : "all";
        Avalonia.Automation.AutomationProperties.SetName(button, name);
        ToolTip.SetTip(button, name + " · " + visible.Length + " 项");
        var caption = Ui.Text(name);
        caption.MaxLines = 1;
        caption.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis;
        caption.VerticalAlignment = VerticalAlignment.Center;
        var count = Ui.Text(visible.Length.ToString(), "muted");
        count.VerticalAlignment = VerticalAlignment.Center;
        var content = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto"), ColumnSpacing = 10 };
        content.Children.Add(caption); Grid.SetColumn(count, 1); content.Children.Add(count);
        button.Content = content;
        button.Margin = new Thickness(0, 0, 6, 0);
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
    private void UpdateNavigation()
    {
        UpdateToolsVisibility();
        // A horizontal StackPanel measures its content naturally, including late-applied styles.
        // The scroll host owns overflow; categories never wrap or use cached text measurements.
        _categoryRail.IsVisible = !_fixedZone.HasValue;
        _fileLayout.RowDefinitions = new RowDefinitions(_fixedZone.HasValue ? "0,*" : "Auto,*");
        Grid.SetRow(_rowsArea, 1);
        ArrangeGroups();
    }
    private void UpdateToolsVisibility()
    {
        _compactTools.IsVisible = true;
        _tools.Classes.Add("compactFileTools");
        _tools.IsVisible = _tools.IsExpanded;
    }
    private void FiltersChanged()
    {
        if (_restoringView) return;
        _limit = 150;
        RenderTiles();
        QueueSaveView();
    }
    private void ClearFilters()
    {
        _restoringView = true;
        try { _search.Text = ""; _type.SelectedIndex = 0; _tag.SelectedIndex = 0; }
        finally { _restoringView = false; }
        FiltersChanged();
    }
    private void RenderTiles()
    {
        RenderCount++;
        var state = _context.Service.State;
        var query = (_search.Text ?? "").Trim();
        var tag = _tag.SelectedIndex > 0 ? _tag.SelectedItem as string : null;
        var filtered = _viewModel.Filter(state, _browseFiles ?? _context.Files.Files, _browseFiles is null ? _zone : null, _ungrouped, query, _type.SelectedItem as string ?? "", tag);
        var sort = _sort.SelectedIndex switch { 1 => "modified", 2 => "type", 3 => "custom", _ => "name" };
        var focusedPath = _tiles.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Classes.Contains("file") && b.IsFocused)?.Tag;
        _tiles.Children.Clear();
        if (_presentation.SelectedIndex == 0 && _zone is null && _browseFiles is null && !_ungrouped)
        {
            foreach (var zone in FileWorkspaceViewModel.VisibleZones(state))
            {
                var items = filtered.Where(f=>f.ZoneId==zone.Id).ToArray();
                var option=state.Document.ZoneOptions.FirstOrDefault(o=>o.ZoneId==zone.Id);
                var content = PopulateTiles(new WrapPanel { Orientation = Orientation.Horizontal },
                    FileWorkspaceViewModel.Sort(state, items, option?.Sort ?? sort), zone.Id);
                var group = new FileGroupCard(zone.Name, items.Length, content,
                    !(_viewModel.View.CollapsedZoneIds?.Contains(zone.Id) ?? false)) { Tag = zone.Id };
                group.Expander.Tag = zone.Id;
                // Save intent immediately, without waiting for the expand animation.
                group.Expander.PropertyChanged += (_, e) => { if (e.Property == Expander.IsExpandedProperty) SaveCollapsed(zone.Id, !group.Expander.IsExpanded); };
                DragDrop.SetAllowDrop(group,true);
                group.AddHandler(DragDrop.DragOverEvent,(_,e)=>{e.DragEffects=DragDropEffects.Link;e.Handled=true;});
                group.AddHandler(DragDrop.DropEvent,async(_,e)=>{e.Handled=true;await _context.Run(()=>Drop(e,zone.Id));});
                _tiles.Children.Add(group);
            }
            var unassigned = filtered.Where(f => f.ZoneId is null).ToArray();
            if (unassigned.Length > 0)
            {
                var content = PopulateTiles(new WrapPanel { Orientation = Orientation.Horizontal },
                    FileWorkspaceViewModel.Sort(state, unassigned, sort), null);
                var group = new FileGroupCard("尚未归类", unassigned.Length, content, true);
                _tiles.Children.Add(group);
            }
        }
        else
        {
            var content = PopulateTiles(new WrapPanel { Orientation = Orientation.Horizontal },
                FileWorkspaceViewModel.Sort(state, filtered, sort), _zone);
            _tiles.Children.Add(content);
        }
        if (filtered.Length == 0 && !_tiles.Children.OfType<FileGroupCard>().Any())
            _tiles.Children.Add(Ui.Text("没有匹配的文件。可调整筛选，或引用文件、映射原目录。", "muted"));
        ArrangeGroups();
        _status.Text = $"{filtered.Length} 项" + (_context.Files.Warnings.Length > 0 ? $"，{_context.Files.Warnings.Length} 个读取提示" : "");
        SummaryChanged?.Invoke(this, EventArgs.Empty);
        _clearFilters.IsVisible = query.Length > 0 || _type.SelectedIndex > 0 || _tag.SelectedIndex > 0;
        ToolTip.SetTip(_status, "分类只改变视觉归属，原始文件位置不变。\n尚未归类：当前没有视觉归属；未分类：默认规则为未知文件保留的分类。" + Environment.NewLine + string.Join(Environment.NewLine,_context.Files.Warnings));
        if (focusedPath is NormalizedPath path)
        {
            UpdateLayout();
            var replacement = _tiles.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.IsEffectivelyVisible && b.Tag is NormalizedPath candidate && candidate == path);
            replacement?.Focus();
        }
    }
    private void ArrangeGroups()
    {
        // Resize existing controls only; shell icons and focus survive viewport changes.
        var available = Math.Max(1, _results.Bounds.Width - 16);
        if (_results.Bounds.Width <= 0) return;
        _tiles.Width = available;
        var columns = Math.Clamp((int)(available / 350), 1, 3);
        foreach (var child in _tiles.Children)
        {
            child.Width = child is FileGroupCard ? Math.Max(1, Math.Floor(available / columns) - 10) : available;
            child.Margin = child is FileGroupCard ? new Thickness(0, 0, 10, 10) : new Thickness(0);
        }
    }
    private Border PopulateTiles(WrapPanel target, DisplayFile[] filtered, Guid? targetZone)
    {
        var host = new Border { Child = target, HorizontalAlignment = HorizontalAlignment.Stretch, MinHeight = filtered.Length == 0 ? 38 : 116 };
        target.Orientation = Orientation.Horizontal;
        target.HorizontalAlignment = HorizontalAlignment.Stretch;
        target.Bind(WidthProperty, new Avalonia.Data.Binding("Bounds.Width") { Source = host });
        void ArrangeCards()
        {
            var width = target.Bounds.Width;
            if (width <= 0) return;
            var columns = Math.Max(1, (int)(width / 144));
            foreach (var card in target.Children.OfType<Button>())
                card.Width = Math.Max(1, Math.Min(160, Math.Floor(width / columns) - 6));
        }
        target.SizeChanged += (_, e) => { if (e.WidthChanged) ArrangeCards(); };
        if (filtered.Length == 0)
            target.Children.Add(Ui.Text("暂无文件 · 可拖入文件或映射原目录", "muted"));
        foreach (var file in filtered.Take(_limit))
        {
            var subtitle = file.IsAvailable ? file.Entry.Kind == FileSystemEntryKind.Directory ? "文件夹" : FileWorkspaceViewModel.IsShortcut(file.Entry) ? "快捷方式" : FormatSize(file.Entry.SizeBytes) : "路径不可用";
            if (file.IsAvailable && file.Entry.LastModifiedAt is { } modified)
                subtitle += " · " + modified.ToLocalTime().ToString("MM-dd HH:mm");
            if (file.Tags.Length > 0) subtitle += " · " + string.Join(' ', file.Tags.Select(t => "#" + t));
            var content = new FileItemCard(FileWorkspaceViewModel.DisplayName(file.Entry), subtitle,
                new ShellImage(_context, file.Entry.Path.Value));
            var button = Ui.Action("", () => _context.Report(file.Entry.Path.Value), "file");
            button.Content = content;
            button.Tag = file.Entry.Path;
            Avalonia.Automation.AutomationProperties.SetName(button, FileWorkspaceViewModel.DisplayName(file.Entry));
            button.AddHandler(InputElement.KeyDownEvent, async (_, e) =>
            {
                if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None) return;
                e.Handled = true;
                await _context.Run(() => Open(file));
            }, RoutingStrategies.Tunnel);
            button.Classes.Add("fileCard");
            button.Width = 106;
            button.MinHeight = 112;
            button.Padding = new Thickness(6, 8);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.Margin = new Thickness(0, 0, 6, 6);
            button.Opacity = file.IsAvailable ? 1 : 0.55;
            ToolTip.SetTip(button, file.Entry.Path.Value + (file.IsAvailable ? "" : "\n原始路径当前不可用，映射仍保留"));
            button.DoubleTapped += async (_, e) => { e.Handled = true; await _context.Run(() => Open(file)); };
            DragSupport.Enable(button, () => "deskpilot:file:" + file.Entry.Path.Value);
            if (targetZone is Guid orderZone && _browseFiles is null)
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
            target.Children.Add(button);
        }
        if (filtered.Length > _limit)
            target.Children.Add(Ui.Action($"再显示 {Math.Min(150, filtered.Length - _limit)} 项（共 {filtered.Length} 项）", () => { _limit += 150; RenderTiles(); }, "ghost"));
        return host;
    }
    private void RestoreView()
    {
        if(_fixedZone.HasValue || _pendingView is not null) return;
        var view=_context.Service.State.ActiveProfile.FileView ?? new();
        if(ReferenceEquals(view,_viewModel.View)) return;
        _restoringView=true;
        _viewModel.Restore(view);
        _presentation.SelectedIndex=view.Mode=="tabs"?1:0;
        _zone=view.SelectedZoneId;
        _ungrouped=view.UnassignedOnly;
        _search.Text=view.Search;
        _type.SelectedItem=view.Type;
        if (_tag.ItemsSource is string[] tags) _tag.SelectedItem = tags.Contains(view.Tag) ? view.Tag : tags.First();
        _restoringView=false;
    }
    private void QueueSaveView()
    {
        if(_restoringView || _fixedZone.HasValue) return;
        var view=CaptureView();
        if (view == _context.Service.State.ActiveProfile.FileView) return;
        _viewModel.Restore(view);
        _pendingView = view;
        _viewSaveTimer.Stop(); _viewSaveTimer.Start();
    }
    public async Task FlushAsync()
    {
        await _flushGate.WaitAsync();
        try
        {
            _viewSaveTimer.Stop();
            if (_fixedZone.HasValue || _restoringView) return;
            // A state change from Settings may precede the queued RestoreView callback.
            // Only a local editing intent may overwrite persisted state; unchanged controls
            // must first adopt the new external view. The comparison also preserves text
            // edits whose deferred TextChanged event has not run yet.
            if (_pendingView is null && CaptureView() == _viewModel.View)
            {
                RestoreView();
                return;
            }
            while (true)
            {
                var profile = _context.Service.State.Document.Profiles.FirstOrDefault(p => p.Id == _profileId);
                if (profile is null) { _pendingView = null; return; }
                // Read controls again after every write: text notifications may still be queued,
                // and another edit may arrive while persistence is awaiting I/O.
                var current = CaptureView();
                if (current == profile.FileView) { _pendingView = null; return; }
                _pendingView = current;
                _viewModel.Restore(current);
                await _context.Service.SaveFileViewAsync(_profileId, current);
                _viewSaveTimer.Stop();
            }
        }
        finally { _flushGate.Release(); }
    }
    private FileViewState CaptureView() => _viewModel.View with { Mode=_presentation.SelectedIndex==1?"tabs":"grouped",SelectedZoneId=_zone,Search=_search.Text??"",Type=_type.SelectedItem as string??"全部类型",Tag=_tag.SelectedIndex>0?_tag.SelectedItem as string:null,UnassignedOnly=_ungrouped };
    private void SaveCollapsed(Guid zone,bool collapsed)
    {
        if ((_viewModel.View.CollapsedZoneIds?.Contains(zone) ?? false) == collapsed) return;
        var ids=(_viewModel.View.CollapsedZoneIds??[]).Where(id=>id!=zone).ToList(); if(collapsed)ids.Add(zone);
        _viewModel.Restore(_viewModel.View with { CollapsedZoneIds=ids.ToArray() });
        QueueSaveView();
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
