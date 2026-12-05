using DeskPilot.Application.Services;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using DeskPilot.Core.Tasks;

namespace DeskPilot.Desktop.Widgets;

public sealed class CalendarWidget : UserControl, ICollapsedSummarySource
{
    public string CollapsedSummary => _selected.ToString("M月d日 dddd") + $" · {Tasks(_selected).Length} 项待办";
    public event EventHandler? SummaryChanged;
    private readonly UiContext _context;
    private readonly TextBlock _title;
    private readonly ComboBox _view;
    private readonly StackPanel _body;
    private TopLevel? _topLevel;
    private DateOnly _selected = DateOnly.FromDateTime(DateTime.Now);
    public DateOnly SelectedDate => _selected;
    public CalendarWidget(UiContext context)
    {
        _context = context;
        var surface=new DeskPilot.Desktop.Views.CalendarSurface(); Content=surface;
        _title=surface.FindControl<TextBlock>("CalendarPeriod")!; _view=surface.FindControl<ComboBox>("CalendarView")!;
        _view.ItemsSource=new[]{"月","周","日"}; _view.SelectedIndex=0;
        _body=surface.FindControl<StackPanel>("CalendarBody")!;
        _body.SizeChanged += (_, _) => UpdateMonthWidth();
        surface.FindControl<Button>("CalendarToday")!.Click+=(_,_)=>{_selected=DateOnly.FromDateTime(DateTime.Now);Render();};
        surface.FindControl<Button>("PreviousPeriod")!.Click+=(_,_)=>Navigate(-1);
        surface.FindControl<Button>("NextPeriod")!.Click+=(_,_)=>Navigate(1);
        surface.FindControl<Button>("CalendarAddTask")!.Click+=async(_,_)=>await context.Run(()=>TaskDialogs.Edit(context,suggestedDate:_selected));
        _view.SelectionChanged += (_, _) => Render();
        Render();
    }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _context.Service.ChangedDetailed += Changed;
        _topLevel = TopLevel.GetTopLevel(this);
        if (_topLevel is not null) _topLevel.ScalingChanged += MonthScalingChanged;
        UpdateMonthWidth();
    }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _context.Service.ChangedDetailed -= Changed;
        if (_topLevel is not null) _topLevel.ScalingChanged -= MonthScalingChanged;
        _topLevel = null;
        base.OnDetachedFromVisualTree(e);
    }
    private void MonthScalingChanged(object? sender, EventArgs e) => UpdateMonthWidth();
    private void UpdateMonthWidth()
    {
        // Seven equal physical-pixel columns prevent accumulated layout rounding drift.
        var scale = _topLevel?.RenderScaling ?? 1;
        var width = Math.Floor(Math.Min(420, _body.Bounds.Width) * scale / 7) * 7 / scale;
        if (width <= 0) return;
        foreach (var monthGrid in _body.Children.OfType<UniformGrid>())
        {
            monthGrid.HorizontalAlignment = HorizontalAlignment.Center;
            monthGrid.Width = width;
        }
    }
    private void Changed(object? sender, WorkbenchChangedEventArgs e) { if (e.Includes(WorkbenchArea.Tasks)) Dispatcher.UIThread.Post(Render); }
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
                days.Children.Add(new TextBlock { Text = label, Classes = { "muted" }, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Stretch });
            _body.Children.Add(days);
            var grid = new UniformGrid { Columns = 7, Rows = 6 };
            var first = new DateOnly(_selected.Year, _selected.Month, 1);
            var start = first.AddDays(-(((int)first.DayOfWeek + 6) % 7));
            for (var i = 0; i < 42; i++)
            {
                var date = start.AddDays(i);
                var count = Tasks(date).Length;
                var button = Ui.Action("", () => { _selected = date; Render(); }, date == _selected ? "primary" : "ghost");
                var cell = new Grid { Height = 32 };
                var number = new TextBlock { Name = "DateNumber", Text = date.Day.ToString(), FontSize = 13, LineHeight = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                number.Bind(TextBlock.ForegroundProperty, button.GetObservable(Button.ForegroundProperty));
                cell.Children.Add(number);
                var marker = new Ellipse { Name = "TaskMarker", Width = 3, Height = 3, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 2), IsVisible = count > 0 };
                marker.Bind(Shape.FillProperty, button.GetObservable(Button.ForegroundProperty));
                cell.Children.Add(marker);
                button.Content = cell;
                Avalonia.Automation.AutomationProperties.SetName(button, date.ToString("yyyy-MM-dd") + "，" + count + "项任务");
                button.Padding = new Thickness(0);
                button.BorderThickness = new Thickness(0);
                button.FontSize = 13;
                button.MinWidth = 24;
                button.Width = 32;
                button.Height = 32;
                button.HorizontalAlignment = HorizontalAlignment.Center;
                button.VerticalAlignment = VerticalAlignment.Center;
                button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                button.VerticalContentAlignment = VerticalAlignment.Stretch;
                button.MinHeight = 32;
                button.Opacity = date.Month == _selected.Month ? 1 : 0.4;
                ToolTip.SetTip(button, date.ToString("yyyy-MM-dd") + " · " + count + " 项任务");
                grid.Children.Add(button);
            }
            _body.Children.Add(grid);
            if (Tasks(_selected).Length > 0) Agenda(_selected);
        }
        else if (_view.SelectedIndex == 1)
        {
            var start = _selected.AddDays(-(((int)_selected.DayOfWeek + 6) % 7));
            for (var i = 0; i < 7; i++)
                Agenda(start.AddDays(i));
        }
        else
            Agenda(_selected);
        UpdateMonthWidth();
        SummaryChanged?.Invoke(this, EventArgs.Empty);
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
