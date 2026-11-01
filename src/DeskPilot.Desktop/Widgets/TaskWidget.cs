using Avalonia.Controls;
using Avalonia;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using DeskPilot.Application.Services;
using DeskPilot.Core.Tasks;
using DeskPilot.Core.Workspaces;

namespace DeskPilot.Desktop.Widgets;

public sealed class TaskWidget : UserControl
{
    private readonly UiContext _context;
    private readonly ComboBox _view = new() { MinWidth = 130 };
    private readonly ComboBox _tag = new() { MinWidth = 100 };
    private readonly TextBox _search = Ui.Input("搜索任务、备注、标签");
    private readonly TextBox _quick = Ui.Named(Ui.Input("添加任务，按 Enter 保存"), "QuickTaskInput");
    private readonly StackPanel _rows = new() { Spacing = 2 };
    private readonly TextBlock _count = Ui.Text("", "muted");
    private readonly HashSet<Guid> _selected = [];
    private readonly WrapPanel _batch;
    private bool _batchMode;
    private int _limit = 100;
    private WorkbenchState? _last;
    private sealed record Choice(string Name, TaskView View, Guid? Id = null)
    {
        public override string ToString() => Name;
    }
    public TaskWidget(UiContext context)
    {
        _context = context;
        _batch = Ui.Row(Ui.Button("完成所选", () => context.Run(() => context.Service.SetCompletedAsync(_selected.ToArray()))),
            Ui.Button("移至清单", () => context.Run(MoveSelection)), Ui.Button("删除所选", () => context.Run(DeleteSelection)));
        _batch.IsVisible = false;
        var head = Ui.Row(Ui.Text("今日与待办", "heading"), _count, Ui.Button("＋", () => context.Run(() => TaskDialogs.Edit(context)), "ghost"),
            Ui.Action("批量", () => { _batchMode = !_batchMode; _batch.IsVisible = _batchMode; _selected.Clear(); RenderRows(); }, "ghost"), Ui.Button("清单", () => context.Run(ManageLists), "ghost"));
        var add = Ui.Named(Ui.Button("添加", () => context.Run(QuickAdd), "primary"), "QuickTaskAdd");
        var quickRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 6 };
        quickRow.Children.Add(_quick);
        Grid.SetColumn(add, 1);
        quickRow.Children.Add(add);
        var top = Ui.Stack(head, Ui.Row(_view, _tag), _search, quickRow, _batch);
        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 10 };
        root.Children.Add(top);
        var scroll = Ui.Scroll(_rows);
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);
        Content = root;
        _quick.KeyDown += async (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; await context.Run(QuickAdd); } };
        _search.TextChanged += (_, _) => { _limit = 100; RenderRows(); };
        _view.SelectionChanged += (_, _) => RenderRows();
        _tag.SelectionChanged += (_, _) => RenderRows();
        Refresh();
    }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _context.Service.Changed += Changed;
    }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _context.Service.Changed -= Changed;
        base.OnDetachedFromVisualTree(e);
    }
    private void Changed(object? sender, EventArgs e) => Dispatcher.UIThread.Post(Refresh);
    private void Refresh()
    {
        var s = _context.Service.State;
        if (_last is not null && ReferenceEquals(_last.Tasks, s.Tasks) && ReferenceEquals(_last.Document.TaskDetails, s.Document.TaskDetails) && ReferenceEquals(_last.Document.Lists, s.Document.Lists))
            return;
        var prior = _view.SelectedItem as Choice;
        var choices = new List<Choice> { new("收件箱", TaskView.Inbox), new("今日", TaskView.Today), new("即将到来", TaskView.Upcoming), new("已逾期", TaskView.Overdue), new("已完成", TaskView.Completed), new("全部未完成", TaskView.All) };
        choices.AddRange(s.Document.Lists.Select(l => new Choice(l.Name, TaskView.List, l.Id)));
        _view.ItemsSource = choices;
        _view.SelectedItem = choices.FirstOrDefault(c => c.View == prior?.View && c.Id == prior.Id) ?? choices[0];
        var tag = _tag.SelectedItem as string;
        var tags = new[] { "全部标签" }.Concat(s.Document.TaskDetails.SelectMany(d => d.Tags).Distinct().Order()).ToArray();
        _tag.ItemsSource = tags;
        _tag.SelectedItem = tags.Contains(tag) ? tag : tags[0];
        _last = s;
        RenderRows();
    }
    private async Task QuickAdd()
    {
        var title = _quick.Text;
        if (string.IsNullOrWhiteSpace(title))
            return;
        var view = _view.SelectedItem as Choice;
        var due = view?.View == TaskView.Today ? new DateTimeOffset(DateTime.Today.AddHours(18)) : (DateTimeOffset?)null;
        await _context.Service.SaveTaskAsync(new(title, ListId: view?.Id, DueAt: due));
        _quick.Text = "";
    }
    private void RenderRows()
    {
        var s = _context.Service.State;
        var choice = _view.SelectedItem as Choice;
        if (choice is null)
            return;
        var tasks = TaskQueries.Filter(s, choice.View, DateOnly.FromDateTime(DateTime.Now), _search.Text ?? "", choice.Id, _tag.SelectedIndex > 0 ? _tag.SelectedItem as string : null);
        _rows.Children.Clear();
        _count.Text = tasks.Length + " 项";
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
        if (_selected.Count > 0 && await Dialogs.Confirm(_context, "删除任务", $"删除所选 {_selected.Count} 项任务？完成历史会保留。"))
        {
            await _context.Service.DeleteTasksAsync(_selected.ToArray());
            _selected.Clear();
        }
    }
    private async Task MoveSelection()
    {
        var lists = _context.Service.State.Document.Lists;
        var select = new ComboBox { ItemsSource = new[] { "收件箱" }.Concat(lists.Select(l => l.Name)).ToArray(), SelectedIndex = 0 };
        var dialog = Dialogs.Form("移动所选任务", select, async () =>
        {
            var list = select.SelectedIndex <= 0 ? (Guid?)null : lists[select.SelectedIndex - 1].Id;
            foreach (var task in _context.Service.State.Tasks.Where(t => _selected.Contains(t.Id)))
            {
                var d = _context.Service.State.Document.TaskDetails.FirstOrDefault(d => d.TaskId == task.Id);
                await _context.Service.SaveTaskAsync(new(task.Title, task.Notes, list, task.Priority, task.DueAt, task.ReminderAt, task.Recurrence, d?.Tags, d?.Subtasks), task.Id);
            }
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
                rows.Children.Add(Ui.Row(Ui.Text(list.Name), Ui.Button("重命名", () => _context.Run(async () => { var name = await Dialogs.Prompt(_context, "清单名称", "名称", list.Name, dialog); if (name is not null) await _context.Service.SaveListAsync(list with { Name = name }); Render(); })), Ui.Button("删除", () => _context.Run(async () => { if (await Dialogs.Confirm(_context, "删除清单", "清单内的任务会回到收件箱。", dialog)) await _context.Service.DeleteListAsync(list.Id); Render(); }))));
        }
        Render();
        dialog.Content = new Border { Padding = new Thickness(20), Child = Ui.Scroll(rows) };
        await _context.ShowDialog(dialog);
    }
}
