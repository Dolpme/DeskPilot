using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace DeskPilot.Desktop.Controls;

public sealed partial class FileItemCard : UserControl
{
    public FileItemCard() => AvaloniaXamlLoader.Load(this);
    public FileItemCard(string title, string detail, Control icon) : this()
    {
        this.FindControl<TextBlock>("FileItemTitle")!.Text = title;
        this.FindControl<TextBlock>("FileRowDetails")!.Text = detail;
        this.FindControl<ContentControl>("FileIconSlot")!.Content = icon;
    }
}