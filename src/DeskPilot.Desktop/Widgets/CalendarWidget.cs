using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using DeskPilot.Core.Tasks;

namespace DeskPilot.Desktop.Widgets;

public sealed class CalendarWidget : UserControl
{
    private readonly UiContext _context;
    private readonly TextBlock _title = Ui.Text("", "heading");
    private readonly ComboBox _view = new() { ItemsSource = new[] { "月", "周", "日" }, SelectedIndex = 0, Width = 64 };
    private readonly StackPanel _body = new() { Spacing = 8 };
    private DateOnly _selected = DateOnly.FromDateTime(DateTime.Now);
    public DateOnly SelectedDate => _selected;
    public CalendarWidget(UiContext context)
    {
        _context = context;
        var head = Ui.Row(Ui.Text("日历", "heading"), _view, Ui.Action("今天", () => { _selected = DateOnly.FromDateTime(DateTime.Now); Render(); }, "ghost"));
        var navigate = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        navigate.Children.Add(Ui.Named(Ui.Action("‹", () => Navigate(-1), "ghost"), "PreviousPeriod"));
        Grid.SetColumn(_title, 1);
        navigate.Children.Add(_title);
        var next = Ui.Named(Ui.Action("›", () => Navigate(1), "ghost"), "NextPeriod");
        Grid.SetColumn(next, 2);
        navigate.Children.Add(next);
        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"), RowSpacing = 6 };
        root.Children.Add(head);
        Grid.SetRow(navigate, 1);
        root.Children.Add(navigate);
        var scroll = Ui.Scroll(_body);
        Grid.SetRow(scroll, 2);
        root.Children.Add(scroll);
        var add = Ui.Named(Ui.Button("＋ 在所选日期添加", () => context.Run(() => TaskDialogs.Edit(context, suggestedDate: _selected)), "ghost"), "CalendarAddTask");
        Grid.SetRow(add, 3);
        root.Children.Add(add);
        Content = root;
        _view.SelectionChanged += (_, _) => Render();
        Render();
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
    private void Changed(object? sender, EventArgs e) => Dispatcher.UIThread.Post(Render);
    private void Navigate(int direction)
    {
        _selected = _view.SelectedIndex switch
        {
            0 => _selected.AddMonths(direction),
            1 => _selected.AddDays(7 * direction),
            _ => _selected.AddDays(direction)
        };
        Render();
    }
    private TaskItem[] Tasks(DateOnly date) => _context.Service.State.Tasks.Where(t => !t.IsCompleted && t.DueAt is DateTimeOffset due && DateOnly.FromDateTime(due.LocalDateTime) == date).OrderBy(t => t.DueAt).ToArray();
    private void Render()
    {
        _title.Text = _selected.ToString("yyyy年 M月");
        _body.Children.Clear();
        if (_view.SelectedIndex == 0)
        {
            var days = new UniformGrid { Columns = 7 };
            foreach (var label in new[] { "一", "二", "三", "四", "五", "六", "日" })
                days.Children.Add(Ui.Text(label, "muted"));
            _body.Children.Add(days);
            var grid = new UniformGrid { Columns = 7, Rows = 6 };
            var first = new DateOnly(_selected.Year, _selected.Month, 1);
            var start = first.AddDays(-(((int)first.DayOfWeek + 6) % 7));
            for (var i = 0; i < 42; i++)
            {
                var date = start.AddDays(i);
                var count = Tasks(date).Length;
                var button = Ui.Action(date.Day + (count > 0 ? "\n·" : ""), () => { _selected = date; Render(); }, date == _selected ? "primary" : "ghost");
                button.Padding = new Thickness(2);
                button.FontSize = 11;
                button.MinWidth = 0;
                button.MinHeight = 30;
                button.Opacity = date.Month == _selected.Month ? 1 : 0.4;
                ToolTip.SetTip(button, date.ToString("yyyy-MM-dd") + " · " + count + " 项任务");
                grid.Children.Add(button);
            }
            _body.Children.Add(grid);
            Agenda(_selected);
        }
        else if (_view.SelectedIndex == 1)
        {
            var start = _selected.AddDays(-(((int)_selected.DayOfWeek + 6) % 7));
            for (var i = 0; i < 7; i++)
                Agenda(start.AddDays(i));
        }
        else
            Agenda(_selected);
    }
    private void Agenda(DateOnly date)
    {
        _body.Children.Add(Ui.Text(date.ToString("MM/dd dddd"), "muted"));
        var tasks = Tasks(date);
        if (tasks.Length == 0)
            _body.Children.Add(Ui.Text("暂无已安排任务", "muted"));
        foreach (var task in tasks)
        {
            var b = Ui.Button(task.DueAt!.Value.LocalDateTime.ToString("HH:mm") + "  " + task.Title, () => _context.Run(() => TaskDialogs.Edit(_context, task.Id)), "ghost");
            b.HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Left;
            _body.Children.Add(b);
        }
    }
}
