using Avalonia.Controls;
using Avalonia;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using DeskPilot.Application.Services;
using DeskPilot.Core.Tasks;
using DeskPilot.Core.Workspaces;

namespace DeskPilot.Desktop.Widgets;

public sealed class TaskWidget : UserControl, IFlushable, ICollapsedSummarySource
{
    public string CollapsedSummary => (_view.SelectedItem?.ToString() ?? "待办") + " · " + (_count.Text ?? "0 项");
    public event EventHandler? SummaryChanged;
    private readonly UiContext _context;
    private readonly Guid _profileId;
    private readonly ComboBox _view;
    private readonly ComboBox _tag;
    private readonly TextBox _search;
    private readonly TextBox _quick;
    private readonly StackPanel _rows;
    private readonly TextBlock _count;
    private readonly TextBlock _destination;
    private readonly Button _clearFilters;
    private readonly HashSet<Guid> _selected = [];
    private readonly WrapPanel _batch;
    private bool _batchMode;
    private readonly Dictionary<long, QuickCapture> _unsavedCaptures = [];
    private sealed class QuickCapture(long revision, TaskDraft draft)
    {
        public long Revision { get; } = revision;
        public TaskDraft Draft { get; } = draft;
        public Task? Attempt { get; set; }
    }
    private long _quickRevision;
    private int _limit = 100;
    private WorkbenchState? _last;
    private sealed record Choice(string Name, TaskView View, Guid? Id = null)
    {
        public override string ToString() => Name;
    }
    public TaskWidget(UiContext context)
    {
        _context = context;
        _profileId = context.Service.State.ActiveProfile.Id;
        var surface=new DeskPilot.Desktop.Views.TaskSurface(); Content=surface;
        _view=surface.FindControl<ComboBox>("TaskView")!; _tag=surface.FindControl<ComboBox>("TaskTag")!;
        _search=surface.FindControl<TextBox>("TaskSearch")!; _quick=surface.FindControl<TextBox>("QuickTaskInput")!;
        ToolTip.SetTip(_quick, "Ctrl+Shift+T 快速记任务；Enter 保存到当前视图");
        _quick.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) _quickRevision++; };
        _rows=surface.FindControl<StackPanel>("TaskRows")!; _count=surface.FindControl<TextBlock>("TaskCount")!;
        _batch=surface.FindControl<WrapPanel>("TaskBatch")!;
        _destination=surface.FindControl<TextBlock>("QuickTaskDestination")!;
        _clearFilters=surface.FindControl<Button>("TaskClearFilters")!;
        _clearFilters.Click+=(_,_)=>{_search.Text="";_tag.SelectedIndex=0;RenderRows();};
        ToolTip.SetTip(surface.FindControl<Button>("TaskDetailsAdd")!, "设置截止时间、提醒、重复、标签和子任务");
        foreach(var button in new[]{Ui.Button("完成所选",()=>context.Run(()=>context.Service.SetCompletedAsync(CaptureSelection()))),Ui.Button("移至清单",()=>context.Run(MoveSelection)),Ui.Button("删除所选",()=>context.Run(DeleteSelection))})_batch.Children.Add(button);
        surface.FindControl<Button>("TaskDetailsAdd")!.Click+=async(_,_)=>await context.Run(()=>TaskDialogs.Edit(context));
        surface.FindControl<Button>("TaskBatchToggle")!.Click+=(_,_)=>{_batchMode=!_batchMode;_batch.IsVisible=_batchMode;_selected.Clear();RenderRows();};
        surface.FindControl<Button>("TaskLists")!.Click+=async(_,_)=>await context.Run(ManageLists);
        surface.FindControl<Button>("QuickTaskAdd")!.Click+=async(_,_)=>await context.Run(QuickAdd);
        _quick.KeyDown += async (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; await context.Run(QuickAdd); } };
        _search.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) { _limit = 100; RenderRows(); } };
        _view.SelectionChanged += (_, _) => RenderRows();
        _tag.SelectionChanged += (_, _) => RenderRows();
        _search.Text = context.Service.State.ActiveProfile.TaskView?.Search ?? "";
        Refresh();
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
    private void Changed(object? sender, WorkbenchChangedEventArgs e) { if (e.Includes(WorkbenchArea.Tasks)) Dispatcher.UIThread.Post(Refresh); }
    private void Refresh()
    {
        var s = _context.Service.State;
        if (_last is not null && ReferenceEquals(_last.Tasks, s.Tasks) && ReferenceEquals(_last.Document.TaskDetails, s.Document.TaskDetails) && ReferenceEquals(_last.Document.Lists, s.Document.Lists))
            return;
        var prior = _view.SelectedItem as Choice;
        var saved = s.Document.Profiles.FirstOrDefault(p => p.Id == _profileId)?.TaskView;
        var desiredView = prior?.View ?? (Enum.TryParse<TaskView>(saved?.View, out var restored) ? restored : TaskView.Inbox);
        var desiredList = prior?.Id ?? saved?.ListId;
        var choices = new List<Choice> { new("收件箱", TaskView.Inbox), new("今日", TaskView.Today), new("即将到来", TaskView.Upcoming), new("已逾期", TaskView.Overdue), new("已完成", TaskView.Completed), new("全部未完成", TaskView.All) };
        choices.AddRange(s.Document.Lists.Select(l => new Choice(l.Name, TaskView.List, l.Id)));
        _view.ItemsSource = choices;
        _view.SelectedItem = choices.FirstOrDefault(c => c.View == desiredView && (desiredView != TaskView.List || c.Id == desiredList)) ?? choices[0];
        var tag = _tag.SelectedItem as string ?? saved?.Tag;
        var tags = new[] { "全部标签" }.Concat(s.Document.TaskDetails.SelectMany(d => d.Tags).Distinct().Order()).ToArray();
        _tag.ItemsSource = tags;
        _tag.SelectedItem = tags.Contains(tag) ? tag : tags[0];
        _last = s;
        RenderRows();
    }
    internal void FocusQuickAdd()
    {
        _quick.BringIntoView();
        _quick.Focus();
    }
    private Task QuickAdd()
    {
        var title = _quick.Text;
        var revision = _quickRevision;
        if (string.IsNullOrWhiteSpace(title)) return Task.CompletedTask;
        if (!_unsavedCaptures.TryGetValue(revision, out var capture))
        {
            var view = _view.SelectedItem as Choice;
            var due = view?.View == TaskView.Today ? new DateTimeOffset(DateTime.Today.AddHours(18)) : (DateTimeOffset?)null;
            capture = new(revision, new(title, ListId: view?.Id, DueAt: due));
            _unsavedCaptures.Add(revision, capture);
        }
        return SaveCapture(capture);
    }
    private Task SaveCapture(QuickCapture capture)
    {
        // Reuse the full attempt while it is in flight; retain the captured destination after failure.
        if (capture.Attempt is { IsCompleted: false }) return capture.Attempt;
        return capture.Attempt = PersistCapture(capture);
    }
    private async Task PersistCapture(QuickCapture capture)
    {
        await _context.Service.SaveTaskAsync(capture.Draft);
        // Only successful persistence releases a submitted draft, even if later input has replaced it.
        _unsavedCaptures.Remove(capture.Revision);
        if (_quickRevision == capture.Revision) _quick.Text = "";
    }
    public async Task FlushAsync()
    {
        while (_unsavedCaptures.Count > 0)
        {
            foreach (var capture in _unsavedCaptures.Values.ToArray())
                if (_unsavedCaptures.ContainsKey(capture.Revision))
                    await SaveCapture(capture);
        }
        if (_view.SelectedItem is Choice selected)
            await _context.Service.SaveTaskViewAsync(_profileId, new(selected.View.ToString(), selected.Id, _search.Text ?? "", _tag.SelectedIndex > 0 ? _tag.SelectedItem as string : null));
    }
    private TaskItem[] CurrentTasks() => _view.SelectedItem is Choice choice
        ? TaskQueries.Filter(_context.Service.State, choice.View, DateOnly.FromDateTime(DateTime.Now), _search.Text ?? "", choice.Id, _tag.SelectedIndex > 0 ? _tag.SelectedItem as string : null)
        : [];
    private Guid[] CaptureSelection()
    {
        // A queued text/change notification must not let an action affect filtered-out tasks.
        _selected.IntersectWith(CurrentTasks().Take(_limit).Select(t => t.Id));
        return _selected.ToArray();
    }
    private void RenderRows()
    {
        var s = _context.Service.State;
        var choice = _view.SelectedItem as Choice;
        if (choice is null)
            return;
        var tasks = CurrentTasks();
        _selected.IntersectWith(tasks.Take(_limit).Select(t => t.Id));
        _rows.Children.Clear();
        _count.Text = tasks.Length + " 项";
        SummaryChanged?.Invoke(this, EventArgs.Empty);
        _destination.Text = choice.View == TaskView.Today ? "新增到今日 · 截止今天 18:00" : choice.Id.HasValue ? "新增到清单：" + choice.Name : "新增到收件箱 · 暂不设置日期";
        _clearFilters.IsVisible = !string.IsNullOrWhiteSpace(_search.Text) || _tag.SelectedIndex > 0;
        foreach (var task in tasks.Take(_limit))
        {
            var check = new CheckBox { IsChecked = _batchMode ? _selected.Contains(task.Id) : task.IsCompleted, VerticalAlignment = VerticalAlignment.Top };
            check.IsCheckedChanged += async (_, _) => { if (_batchMode) { if (check.IsChecked == true) _selected.Add(task.Id); else _selected.Remove(task.Id); } else await _context.Run(() => _context.Service.SetCompletedAsync([task.Id], check.IsChecked == true)); };
            var title = Ui.Text(task.Title);
            title.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis;
            title.MaxLines = 2;
            var details = s.Document.TaskDetails.FirstOrDefault(d => d.TaskId == task.Id);
            var meta = new List<string>();
            if (task.DueAt is DateTimeOffset due)
                meta.Add(due.LocalDateTime.ToString("MM/dd HH:mm"));
            if (task.Priority > TaskPriority.None)
                meta.Add(new[] { "", "低", "中", "高" }[(int)task.Priority] + "优先级");
            if (task.Recurrence is not null)
                meta.Add("↻ 重复");
            if (task.ReminderAt.HasValue)
                meta.Add("提醒");
            if (details?.Tags.Length > 0)
                meta.Add(string.Join(' ', details.Tags.Select(t => "#" + t)));
            var text = Ui.Stack(title, Ui.Text(string.Join(" · ", meta), "muted"));
            if (details?.Subtasks.Length > 0)
                foreach (var sub in details.Subtasks)
                {
                    var subCheck = new CheckBox { Content = sub.Title, IsChecked = sub.IsCompleted, FontSize = 11 };
                    subCheck.IsCheckedChanged += async (_, _) => await _context.Run(() => _context.Service.SetSubtaskAsync(task.Id, sub.Id, subCheck.IsChecked == true));
                    text.Children.Add(subCheck);
                }
            var open = Ui.Button("", () => _context.Run(() => TaskDialogs.Edit(_context, task.Id)), "ghost");
            open.Content = text;
            open.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 5 };
            row.Children.Add(check);
            Grid.SetColumn(open, 1);
            row.Children.Add(open);
            if (task.ReminderAt.HasValue && !task.IsCompleted)
            {
                var snooze = Ui.Button("稍后", () => _context.Run(() => _context.Service.SnoozeAsync(task.Id, DateTimeOffset.Now.AddMinutes(10)), "已延后 10 分钟"), "ghost");
                Grid.SetColumn(snooze, 2);
                row.Children.Add(snooze);
            }
            var border = new Border { Child = row };
            border.Classes.Add("row");
            _rows.Children.Add(border);
        }
        if (tasks.Length == 0)
            _rows.Children.Add(Ui.Text("这里还没有任务。添加一项，让今天更有条理。", "muted"));
        if (tasks.Length > _limit)
            _rows.Children.Add(Ui.Action("加载更多", () => { _limit += 100; RenderRows(); }));
    }
    private async Task DeleteSelection()
    {
        var selected = CaptureSelection();
        if (selected.Length > 0 && await Dialogs.Confirm(_context, "删除任务", $"删除所选 {selected.Length} 项任务？完成历史会保留。"))
        {
            await _context.Service.DeleteTasksAsync(selected);
            _selected.ExceptWith(selected);
            RenderRows();
        }
    }
    private async Task MoveSelection()
    {
        var selected = CaptureSelection();
        if (selected.Length == 0) return;
        var lists = _context.Service.State.Document.Lists;
        var select = new ComboBox { ItemsSource = new[] { "收件箱" }.Concat(lists.Select(l => l.Name)).ToArray(), SelectedIndex = 0 };
        var dialog = Dialogs.Form("移动所选任务", select, async () =>
        {
            var list = select.SelectedIndex <= 0 ? (Guid?)null : lists[select.SelectedIndex - 1].Id;
            await _context.Service.MoveTasksAsync(selected, list);
            _selected.ExceptWith(selected);
            RenderRows();
        }, out _);
        dialog.Height = 260;
        await _context.ShowDialog(dialog);
    }
    private async Task ManageLists()
    {
        var rows = new StackPanel { Spacing = 10 };
        var dialog = new Window { Title = "DeskPilot · 管理清单", Width = 500, Height = 480 };
        void Render()
        {
            rows.Children.Clear();
            rows.Children.Add(Ui.Button("＋ 新建清单", () => _context.Run(async () => { var name = await Dialogs.Prompt(_context, "新建清单", "清单名称", owner: dialog); if (name is not null) await _context.Service.SaveListAsync(new(Guid.NewGuid(), name)); Render(); })));
            foreach (var list in _context.Service.State.Document.Lists)
                rows.Children.Add(Ui.Row(Ui.Text(list.Name), Ui.Button("重命名", () => _context.Run(async () => { var name = await Dialogs.Prompt(_context, "清单名称", "名称", list.Name, dialog); if (name is not null) await _context.Service.SaveListAsync(list with { Name = name }); Render(); })), Ui.Button("删除", () => _context.Run(async () => { if (await Dialogs.Confirm(_context, "删除清单", "清单内的任务会回到收件箱。", dialog)) { await FlushAsync(); await _context.Service.DeleteListAsync(list.Id); } Render(); }))));
        }
        Render();
        dialog.Content = new Border { Padding = new Thickness(20), Child = Ui.Scroll(rows) };
        await _context.ShowDialog(dialog);
    }
}
