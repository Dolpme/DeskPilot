using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia;

namespace DeskPilot.Desktop.Views;

public sealed partial class SettingsSurface : UserControl
{
    public SettingsSurface()
    {
        AvaloniaXamlLoader.Load(this);
        var columns = this.FindControl<Grid>("SettingsColumns")!;
        var preview = this.FindControl<Border>("SettingsPreview")!;
        SizeChanged += (_, _) =>
        {
            var narrow = Bounds.Width < 1080;
            columns.ColumnDefinitions = new ColumnDefinitions(narrow ? "*" : "*,310");
            Grid.SetColumn(preview, narrow ? 0 : 1);
            Grid.SetRow(preview, narrow ? 1 : 0);
        };
        var buttons = new[] { "NavAppearance", "NavFiles", "NavRules", "NavSystem", "NavData", "NavAbout" };
        for (var i = 0; i < buttons.Length; i++)
        {
            var page = i;
            this.FindControl<Button>(buttons[i])!.Click += (_, _) => SelectPage(page);
        }
        SelectPage(1);
    }
    public void SelectPage(int page)
    {
        var panes = new[] { "AppearanceContent", "FilesContent", "RulesContent", "SystemContent", "DataContent", "AboutContent" };
        var buttons = new[] { "NavAppearance", "NavFiles", "NavRules", "NavSystem", "NavData", "NavAbout" };
        var titles = new[] { "外观与工作空间", "桌面文件管理", "自动分类规则", "提醒与系统", "数据与备份", "关于 DeskPilot" };
        for (var i = 0; i < panes.Length; i++)
        {
            this.FindControl<Control>(panes[i])!.IsVisible = i == page || (page == 1 && i == 2);
            this.FindControl<Button>(buttons[i])!.Classes.Set("primary", i == page);
        }
        this.FindControl<TextBlock>("SettingsPageTitle")!.Text = titles[page];
        // Pages share a viewport, not a scroll position. Move focus out of the old
        // page before resetting so its focused editor cannot scroll the new page.
        this.FindControl<Button>(buttons[page])!.Focus();
        this.FindControl<ScrollViewer>("SettingsContentScroll")!.Offset = default;
    }
}
