using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace DeskPilot.Desktop.Controls;

public sealed partial class RuleSummaryRow : UserControl
{
    public RuleSummaryRow() => AvaloniaXamlLoader.Load(this);
    public RuleSummaryRow(string title, string conditions, bool? enabled, Action<bool> toggle, Func<Task> edit) : this()
    {
        this.FindControl<TextBlock>("RuleTitle")!.Text = title;
        this.FindControl<TextBlock>("RuleConditions")!.Text = conditions;
        var check = this.FindControl<CheckBox>("RuleEnabled")!;
        check.IsChecked = enabled;
        check.IsCheckedChanged += (_, _) => toggle(check.IsChecked == true);
        this.FindControl<Button>("RuleEdit")!.Click += async (_, _) => await edit();
    }
}