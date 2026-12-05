using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace DeskPilot.Desktop.Controls;

public sealed partial class FileGroupCard : UserControl
{
    public Expander Expander { get; }
    public FileGroupCard()
    {
        AvaloniaXamlLoader.Load(this);
        Expander = this.FindControl<Expander>("GroupExpander")!;
    }
    public FileGroupCard(string title, int count, Control content, bool expanded) : this()
    {
        this.FindControl<TextBlock>("GroupTitle")!.Text = title;
        this.FindControl<TextBlock>("GroupCount")!.Text = count + " 项";
        var body = this.FindControl<ContentControl>("GroupBody")!;
        body.Content = content;
        // Empty categories remain visible drop targets without repeating an empty-state card.
        // Keep the expansion intent so incoming files respect the user's saved state.
        body.IsVisible = count > 0;
        if (count == 0) ToolTip.SetTip(this, "空分类 · 将文件拖到标题即可归类，原始位置不变");
        Expander.IsExpanded = expanded;
        Avalonia.Automation.AutomationProperties.SetName(Expander, title + " · " + count + " 项");
    }
}