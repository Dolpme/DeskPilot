using Avalonia.Controls;
using Avalonia.VisualTree;

namespace DeskPilot.Desktop;

// Layout metadata only: never log task/note text or file names.
internal static class WorkspaceDiagnostics
{
    public static string Describe(Window window)
    {
        var names = new HashSet<string> { "WorkspaceScroll", "WorkspaceBody", "TasksPanel", "NotesPanel", "CalendarPanel", "FilesPanel", "DockPanel", "WidgetContent" };
        var panels = window.GetVisualDescendants().OfType<Control>()
            .Where(c => c.Name is not null && names.Contains(c.Name))
            .Select(c => $"{c.Name}:visible={c.IsVisible}/{c.IsEffectivelyVisible},bounds={c.Bounds}");
        var layer = window is WidgetWindow widget ? $",layer={widget.LayerResult}" : "";
        return $"Layout: type={window.GetType().Name},visible={window.IsVisible},state={window.WindowState},client={window.ClientSize},scale={window.RenderScaling}{layer}; " + string.Join("; ", panels);
    }
}
