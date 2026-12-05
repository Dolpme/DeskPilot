using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace DeskPilot.Desktop.Views;

public sealed partial class DockSurface : UserControl
{
    public DockSurface() => AvaloniaXamlLoader.Load(this);
}
