using Avalonia.Controls;
using DeskPilot.Core.Workspaces;
using DeskPilot.Desktop.Widgets;

namespace DeskPilot.Desktop;

internal static class WidgetFactory
{
    public static Control Create(UiContext context, WidgetState state) => state.Kind switch
    {
        WidgetKind.FileBrowser => new FileWidget(context, state.ZoneId),
        WidgetKind.Todo => new TaskWidget(context),
        WidgetKind.Calendar => new CalendarWidget(context),
        WidgetKind.Notes => new NotesWidget(context, state.NoteId),
        WidgetKind.AppDock => new DockWidget(context),
        _ => Ui.Text("不支持的组件")
    };
    public static string Title(UiContext context, WidgetState state) => state.Kind switch
    {
        WidgetKind.FileBrowser => context.Service.State.Zones.FirstOrDefault(z => z.Id == state.ZoneId)?.Name ?? "文件工作区",
        WidgetKind.Todo => "待办事项",
        WidgetKind.Calendar => "日历",
        WidgetKind.Notes => context.Service.State.Document.Notes.FirstOrDefault(n => n.Id == state.NoteId)?.Title ?? "便签",
        WidgetKind.AppDock => "启动台",
        _ => "组件"
    };
}
