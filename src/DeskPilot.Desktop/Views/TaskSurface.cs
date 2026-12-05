using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace DeskPilot.Desktop.Views;

public sealed partial class TaskSurface : UserControl
{
    public TaskSurface() => AvaloniaXamlLoader.Load(this);
}
