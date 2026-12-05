using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace DeskPilot.Desktop.Views;

public sealed partial class NotesSurface : UserControl
{
    public NotesSurface() => AvaloniaXamlLoader.Load(this);
}
