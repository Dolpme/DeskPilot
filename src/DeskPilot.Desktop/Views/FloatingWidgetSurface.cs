using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace DeskPilot.Desktop.Views;

public sealed partial class FloatingWidgetSurface : UserControl
{
    public FloatingWidgetSurface() => AvaloniaXamlLoader.Load(this);
}
