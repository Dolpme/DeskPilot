using Avalonia.Controls;
using DeskPilot.Application.Services;
using DeskPilot.Core.Tasks;
using DeskPilot.Core.Workspaces;

namespace DeskPilot.Desktop;

internal static class TaskDialogs
{
    public static async Task Edit(UiContext context, Guid? id = null, DateOnly? suggestedDate = null)
    {
        var state = context.Service.State;
        var task = state.Tasks.FirstOrDefault(t => t.Id == id);
        var details = state.Document.TaskDetails.FirstOrDefault(d => d.TaskId == id);
        var title = Ui.Named(Ui.Input("任务标题", task?.Title), "TaskTitleInput");
        var notes = Ui.Input("任务备注", task?.Notes);
        notes.AcceptsReturn = true;
        notes.MinHeight = 90;
        var lists = state.Document.Lists;
        var list = new ComboBox { ItemsSource = new[] { "收件箱" }.Concat(lists.Select(l => l.Name)).ToArray(), SelectedIndex = task?.ListId is Guid lid ? Array.FindIndex(lists, l => l.Id == lid) + 1 : 0 };
        var priority = new ComboBox { ItemsSource = new[] { "无优先级", "低优先级", "中优先级", "高优先级" }, SelectedIndex = (int)(task?.Priority ?? TaskPriority.None) };
        var hasDue = new CheckBox { Content = "设置截止日期", IsChecked = task?.DueAt.HasValue == true || suggestedDate.HasValue };
        var dueLocal = task?.DueAt?.LocalDateTime ?? suggestedDate?.ToDateTime(new TimeOnly(18, 0)) ?? DateTime.Today.AddHours(18);
        var dueDate = new DatePicker { SelectedDate = new DateTimeOffset(dueLocal.Date) };
        var dueTime = new TimePicker { SelectedTime = dueLocal.TimeOfDay, ClockIdentifier = "24HourClock" };
        var hasReminder = new CheckBox { Content = "提醒（DeskPilot 后台运行时）", IsChecked = task?.ReminderAt.HasValue == true };
        var reminderLocal = task?.ReminderAt?.LocalDateTime ?? dueLocal.AddMinutes(-15);
        var remindDate = new DatePicker { SelectedDate = new DateTimeOffset(reminderLocal.Date) };
        var remindTime = new TimePicker { SelectedTime = reminderLocal.TimeOfDay, ClockIdentifier = "24HourClock" };
        var repeat = new ComboBox { ItemsSource = new[] { "不重复", "每天", "每周", "每月", "每年" }, SelectedIndex = task?.Recurrence is { } rule ? (int)rule.Frequency + 1 : 0 };
        var interval = new NumericUpDown { Minimum = 1, Maximum = 365, Value = task?.Recurrence?.Interval ?? 1, Width = 100 };
        var dayOfMonth = new NumericUpDown { Minimum = 1, Maximum = 31, Value = task?.Recurrence?.DayOfMonth ?? dueLocal.Day, Width = 100 };
        var weekdays = new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday };
        var dayChecks = weekdays.Select((d, i) => new CheckBox { Content = new[] { "一", "二", "三", "四", "五", "六", "日" }[i], IsChecked = task?.Recurrence?.DaysOfWeek.Contains(d) ?? d == dueLocal.DayOfWeek }).ToArray();
        var daysRow = Ui.Row(dayChecks);
        var monthRow = Ui.Label("每月第几日（短月使用月末）", dayOfMonth);
        void RepeatVisibility()
        {
            daysRow.IsVisible = repeat.SelectedIndex == 2;
            monthRow.IsVisible = repeat.SelectedIndex == 3;
            interval.IsEnabled = repeat.SelectedIndex > 0;
        }
        repeat.SelectionChanged += (_, _) => RepeatVisibility();
        RepeatVisibility();
        var tags = Ui.Input("标签，以逗号分隔", string.Join(", ", details?.Tags ?? []));
        var subtasks = Ui.Input("每行一个子任务", string.Join(Environment.NewLine, details?.Subtasks.Select(s => s.Title) ?? []));
        subtasks.AcceptsReturn = true;
        subtasks.MinHeight = 100;
        var fields = Ui.Stack(Ui.Label("标题", title), Ui.Row(Ui.Label("清单", list), Ui.Label("优先级", priority)), Ui.Label("备注", notes), hasDue, Ui.Row(dueDate, dueTime), hasReminder, Ui.Row(remindDate, remindTime),
            Ui.Row(Ui.Label("重复", repeat), Ui.Label("间隔", interval)), daysRow, monthRow, Ui.Label("标签", tags), Ui.Label("子任务", subtasks));
        var dialog = Dialogs.Form(id.HasValue ? "编辑任务" : "新建任务", fields, async () =>
        {
            var due = hasDue.IsChecked == true ? ReadDate(dueDate, dueTime) : (DateTimeOffset?)null;
            RecurrenceRule? recurrence = null;
            if (repeat.SelectedIndex > 0)
                recurrence = RecurrenceRule.Create((RecurrenceFrequency)(repeat.SelectedIndex - 1), (int)(interval.Value ?? 1), repeat.SelectedIndex == 2 ? weekdays.Where((_, i) => dayChecks[i].IsChecked == true) : null, repeat.SelectedIndex == 3 ? (int)(dayOfMonth.Value ?? 1) : null);
            var lines = (subtasks.Text ?? "").Split(['\r', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            var subs = lines.Select((line, i) => details?.Subtasks.ElementAtOrDefault(i) is { } prior ? prior with { Title = line } : new Subtask(Guid.NewGuid(), line)).ToArray();
            await context.Service.SaveTaskAsync(new(title.Text ?? "", notes.Text, list.SelectedIndex > 0 ? lists[list.SelectedIndex - 1].Id : null, (TaskPriority)priority.SelectedIndex, due,
                hasReminder.IsChecked == true ? ReadDate(remindDate, remindTime) : null, recurrence, (tags.Text ?? "").Split([',', '，'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries), subs), id);
        }, out var save);
        save.Name = "TaskEditorSave";
        dialog.Height = 800;
        if (id is Guid taskId)
            fields.Children.Add(Ui.Button("删除任务", () => context.Run(async () => { if (await Dialogs.Confirm(context, "删除任务", "删除这项任务？完成历史保留。", dialog)) { await context.Service.DeleteTasksAsync([taskId]); dialog.Close(); } }), "ghost"));
        dialog.Opened += (_, _) => title.Focus();
        await context.ShowDialog(dialog);
    }
    private static DateTimeOffset ReadDate(DatePicker date, TimePicker time)
    {
        var local = (date.SelectedDate?.Date ?? DateTime.Today) + (time.SelectedTime ?? TimeSpan.Zero);
        if (TimeZoneInfo.Local.IsInvalidTime(local))
            throw new ArgumentException("所选时间位于夏令时跳过区间，请选择其他时间。");
        return new DateTimeOffset(local, TimeZoneInfo.Local.GetUtcOffset(local));
    }
}
