namespace DeskPilot.Core.Workspaces;

public enum WorkspaceMode
{
    Unified = 0,
    Floating = 1
}

public enum WidgetKind
{
    FileBrowser = 0,
    Todo = 1,
    Calendar = 2,
    Notes = 3,
    AppDock = 4,
    Weather = 5,
    News = 6
}

public sealed record WidgetPlacement(
    Guid Id,
    WidgetKind Kind,
    double X,
    double Y,
    double Width,
    double Height,
    int ZOrder,
    bool IsVisible,
    string? DisplayId = null)
{
    public static WidgetPlacement Create(
        WidgetKind kind,
        double x,
        double y,
        double width,
        double height,
        int zOrder = 0,
        string? displayId = null)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(width) || !double.IsFinite(height))
        {
            throw new ArgumentOutOfRangeException(nameof(width), "Widget geometry must contain finite values.");
        }

        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "Widget dimensions must be positive.");
        }

        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        return new WidgetPlacement(Guid.NewGuid(), kind, x, y, width, height, zOrder, true, displayId);
    }
}

public sealed record WorkspaceLayout(
    Guid Id,
    string Name,
    WorkspaceMode Mode,
    IReadOnlyList<WidgetPlacement> Widgets,
    DateTimeOffset UpdatedAt)
{
    public static WorkspaceLayout Create(
        string name,
        WorkspaceMode mode,
        IEnumerable<WidgetPlacement> widgets,
        DateTimeOffset updatedAt,
        Guid? id = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(widgets);
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Layout id cannot be empty.", nameof(id));
        }

        if (!Enum.IsDefined(mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode));
        }

        var items = widgets.ToArray();
        if (items.Any(item => item is null))
        {
            throw new ArgumentException("Widgets cannot contain null values.", nameof(widgets));
        }

        if (items.Select(item => item.Id).Distinct().Count() != items.Length)
        {
            throw new ArgumentException("Widget ids must be unique within a layout.", nameof(widgets));
        }

        return new WorkspaceLayout(id ?? Guid.NewGuid(), name.Trim(), mode, items, updatedAt);
    }
}
