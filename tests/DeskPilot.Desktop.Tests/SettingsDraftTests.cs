using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using DeskPilot.Core.Files;
using DeskPilot.Desktop.ViewModels;
using DeskPilot.Desktop.Views;
using Xunit;

namespace DeskPilot.Desktop.Tests;

public sealed class SettingsDraftTests
{
    [Fact]
    public void CancelledRuleDraft_DoesNotChangeOriginalRules()
    {
        var original = DefaultFileCategories.Rules();
        var rule = original[0];
        var draft = new SettingsDraft(original);
        draft.SetEnabled(rule.Id, false);
        draft.Remove(original[1].Id);
        Assert.True(rule.IsEnabled);
        Assert.Equal(original.Length - 1, draft.Rules.Count);
        Assert.True(draft.RulesChanged);
        Assert.Contains(original, r => r.Id == original[1].Id);
    }
    [Fact]
    public void RestoreDefaults_PreservesUserRulesAndCanBeAppliedThenEditedAgain()
    {
        var custom = ClassificationRule.Create("客户文档", 100, DefaultFileCategories.ZoneId("文档"),
            [ClassificationCondition.Create(ClassificationConditionType.FileNameContains, "client")]);
        var draft = new SettingsDraft([custom]);
        draft.RestoreDefaults();
        Assert.Contains(custom, draft.Rules);
        Assert.Equal(DefaultFileCategories.Rules().Length + 1, draft.Rules.Count);
        Assert.True(draft.RestoreMissingCategories);
        draft.Accept();
        Assert.False(draft.RulesChanged);
        draft.SetEnabled(custom.Id, false);
        Assert.True(draft.RulesChanged);
        Assert.False(draft.Rules.Single(r => r.Id == custom.Id).IsEnabled);
        Assert.True(custom.IsEnabled);
    }
    [AvaloniaTheory]
    [InlineData(900, 600)]
    [InlineData(1280, 820)]
    public void SettingsCenter_NavigationAndPreviewRemainReachable(int width, int height)
    {
        var surface = new SettingsSurface();
        var window = new Window { Width = width, Height = height, Content = surface }; window.Show(); window.UpdateLayout();
        try
        {
            T Find<T>(string name) where T : Control => surface.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
            foreach (var (page, pane) in new[] { (0, "AppearanceContent"), (1, "FilesContent"), (2, "RulesContent"), (3, "SystemContent"), (4, "DataContent"), (5, "AboutContent") })
            {
                surface.SelectPage(page); window.UpdateLayout();
                Assert.True(Find<Control>(pane).IsEffectivelyVisible);
            }
            var preview = Find<Border>("SettingsPreview");
            Assert.True(preview.IsEffectivelyVisible);
            var columns = Find<Grid>("SettingsColumns");
            Assert.Equal(width < 1080 ? 0 : 1, Grid.GetColumn(preview));
            Assert.Equal(width < 1080 ? 1 : 0, Grid.GetRow(preview));
            Assert.True(preview.Bounds.Width <= columns.Bounds.Width);
            foreach (var name in new[] { "SettingsCancel", "SettingsApply", "SettingsSave" })
            {
                var button = Find<Button>(name);
                Assert.True(button.IsEffectivelyVisible);
                var bottom = button.TranslatePoint(new Avalonia.Point(0, button.Bounds.Height), window)!.Value.Y;
                Assert.InRange(bottom, 1, height);
            }
        }
        finally { window.Close(); }
    }
}