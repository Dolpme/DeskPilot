using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using DeskPilot.Application.Abstractions;
using DeskPilot.Application.Services;
using DeskPilot.Core.Workspaces;
using DeskPilot.Core.Files;
using DeskPilot.Desktop;
using DeskPilot.Desktop.Widgets;
using DeskPilot.Infrastructure.Persistence;
using DeskPilot.Windows;
using Xunit;

namespace DeskPilot.Desktop.Tests;

public sealed class FileWorkspaceExperienceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(),"DeskPilotR2Ui",Guid.NewGuid().ToString("N"));
    private async Task<WorkbenchService> Open()
    {
        var db = new SqliteDatabase(Path.Combine(_dir,"test.db")); await db.InitializeAsync();
        var service = new WorkbenchService(new SqliteWorkbenchRepository(db), new SystemClock()); await service.InitializeAsync(); return service;
    }
    [AvaloniaFact]
    public async Task SavingNote_DoesNotRebuildFileTiles()
    {
        using var service = await Open(); var context = new UiContext(service,new WindowsFileCatalog());
        var files = new FileWidget(context); var window = new Window { Content=files, Width=800, Height=600 }; window.Show();
        try
        {
            await context.Files.RefreshAsync(); await Task.Delay(100); var before = files.RenderCount;
            await service.SaveNoteAsync(new(Guid.NewGuid(),"便签","仅更新便签","sand",DateTimeOffset.UtcNow)); await Task.Delay(100);
            Assert.Equal(before,files.RenderCount);
        }
        finally { window.Close(); }
    }
    [AvaloniaFact]
    public async Task MovingAnotherComponent_DoesNotRebuildFileTiles()
    {
        using var service = await Open(); var context = new UiContext(service,new WindowsFileCatalog());
        var files = new FileWidget(context); var window = new Window { Content=files,Width=800,Height=600 }; window.Show();
        try
        {
            await context.Files.RefreshAsync(); await Task.Delay(100); var before=files.RenderCount;
            var profile=service.State.ActiveProfile; var calendar=profile.Widgets.First(w=>w.Kind==WidgetKind.Calendar);
            await service.SaveWidgetAsync(profile.Id,calendar with { X=calendar.X+20 }); await Task.Delay(100);
            Assert.Equal(before,files.RenderCount);
        }
        finally { window.Close(); }
    }
    [AvaloniaFact]
    public async Task GroupedWorkspace_ShowsMultipleCategoriesInOneComponent()
    {
        using var service = await Open(); var folder=Path.Combine(_dir,"portal"); Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder,"report.pdf"),"document"); await File.WriteAllTextAsync(Path.Combine(folder,"photo.png"),"image");
        await service.AddZoneAsync("显式映射目录",folder);
        var context=new UiContext(service,new WindowsFileCatalog()); await context.Files.RefreshAsync();
        var widget=new FileWidget(context); var window=new Window { Content=widget,Width=900,Height=700 }; window.Show();
        try
        {
            await Task.Delay(80);
            var groups=widget.GetVisualDescendants().OfType<Expander>().ToArray();
            Assert.Contains(groups,g=>Equals(g.Tag,service.State.Zones.Single(z=>z.Name=="文档").Id));
            Assert.Contains(groups,g=>Equals(g.Tag,service.State.Zones.Single(z=>z.Name=="图像").Id));
            Assert.Single(context.Files.Files,f=>f.Entry.Name=="report.pdf");
            Assert.Single(context.Files.Files,f=>f.Entry.Name=="photo.png");
        }
        finally { window.Close(); }
    }
    [AvaloniaFact]
    public async Task TabsAndSearch_RestoreAfterRecreationWithoutChangingMembership()
    {
        using var service = await Open(); var context = new UiContext(service,new WindowsFileCatalog());
        var widget = new FileWidget(context); var window = new Window { Content=widget,Width=800,Height=700 }; window.Show();
        var memberships = service.State.Memberships;
        try
        {
            window.UpdateLayout();
            var toolsToggle = widget.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().Single(t => t.Name == "CompactFileTools");
            toolsToggle.IsChecked = true; window.UpdateLayout();
            widget.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="PresentationMode").SelectedIndex=1;
            toolsToggle.IsChecked = false; window.UpdateLayout();
            widget.GetVisualDescendants().OfType<TextBox>().Single(t=>t.Name=="FileSearch").Text="保存的搜索";
            await widget.FlushAsync();
        }
        finally { window.Close(); }
        var replacement=new FileWidget(context); var second=new Window { Content=replacement,Width=800,Height=700 }; second.Show();
        try
        {
            second.UpdateLayout();
            var toolsToggle = replacement.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().Single(t => t.Name == "CompactFileTools");
            toolsToggle.IsChecked = true; second.UpdateLayout();
            Assert.Equal(1,replacement.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="PresentationMode").SelectedIndex);
            toolsToggle.IsChecked = false; second.UpdateLayout();
            Assert.Equal("保存的搜索",replacement.GetVisualDescendants().OfType<TextBox>().Single(t=>t.Name=="FileSearch").Text);
            Assert.Equal(memberships,service.State.Memberships);
        }
        finally { second.Close(); }
    }
    [AvaloniaFact]
    public async Task CompactWorkspace_ProvidesAllHorizontalCategoriesAndCollapsibleTools()
    {
        using var service=await Open(); var widget=new FileWidget(new(service,new WindowsFileCatalog()));
        var window=new Window { Content=widget,Width=440,Height=440 }; window.Show();
        try
        {
            window.UpdateLayout(); await Task.Delay(40);
            var navigation = widget.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "CategoryNavigation");
            Assert.True(navigation.IsEffectivelyVisible);
            Assert.Equal(Avalonia.Layout.Orientation.Horizontal, navigation.Orientation);
            Assert.DoesNotContain(widget.GetVisualDescendants().OfType<Button>(), b => b.Name == "CategoryMore");
            var memberships = service.State.Memberships;
            foreach (var zone in service.State.Zones)
                Assert.Contains(navigation.Children.OfType<Button>(), b => Equals(b.Tag, zone.Id));
            var selectedZone = service.State.Zones.First();
            navigation.Children.OfType<Button>().Single(b => Equals(b.Tag, selectedZone.Id))
                .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Contains(navigation.Children.OfType<Button>(), b => Equals(b.Tag, selectedZone.Id) && b.Classes.Contains("active"));
            foreach (var zone in service.State.Zones)
                Assert.Contains(navigation.Children.OfType<Button>(), b => Equals(b.Tag, zone.Id));
            Assert.Equal(memberships, service.State.Memberships);
            var sidebar = widget.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "CategorySidebar");
            var rows = widget.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "FileRowsArea");
            Assert.True(rows.TranslatePoint(default, widget)!.Value.Y >= sidebar.TranslatePoint(default, widget)!.Value.Y + sidebar.Bounds.Height);
            var categories = widget.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "CategoryScroll");
            Assert.True(categories.Extent.Width > categories.Viewport.Width, "Compact navigation must scroll horizontally to every empty category.");
            var tools=widget.GetVisualDescendants().OfType<Expander>().Single(e=>e.Name=="FileTools");
            Assert.False(tools.IsExpanded);
            Assert.False(tools.IsVisible);
            var toggle = widget.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().Single(t=>t.Name=="CompactFileTools");
            var search = widget.GetVisualDescendants().OfType<TextBox>().Single(t=>t.Name=="FileSearch");
            Assert.True(toggle.IsEffectivelyVisible);
            Assert.InRange(Math.Abs(toggle.TranslatePoint(default,widget)!.Value.Y-search.TranslatePoint(default,widget)!.Value.Y),0,2);
            toggle.IsChecked=true; window.UpdateLayout();
            Assert.True(tools.IsExpanded);
            Assert.Contains(widget.GetVisualDescendants().OfType<Button>(),b=>Equals(b.Content,"分类规则") && b.IsEffectivelyVisible);
            tools.IsExpanded=false; window.UpdateLayout();
            Assert.False(toggle.IsChecked);
            Assert.False(tools.IsVisible);
        }
        finally { window.Close(); }
    }
    [AvaloniaFact]
    public async Task CatalogRefresh_ShowsActualLoadingStateAndClearsItAfterSuccessOrFailure()
    {
        using var service=await Open();
        foreach(var fail in new[]{false,true})
        {
            var catalog=new BlockingCatalog(); var context=new UiContext(service,catalog); var widget=new FileWidget(context);
            var window=new Window { Content=widget,Width=800,Height=650 };window.Show();window.UpdateLayout();
            var refresh=context.Files.RefreshAsync();
            try
            {
                await catalog.Entered.Task;
                await DrainDispatcher();
                var progress=widget.GetVisualDescendants().OfType<ProgressBar>().Single(p=>p.Name=="FileLoading");
                Assert.True(progress.IsVisible);
                if(fail)catalog.Continue.SetException(new IOException("catalog failure fixture"));else catalog.Continue.SetResult(new([],[]));
                if(fail)await Assert.ThrowsAsync<IOException>(()=>refresh);else await refresh;
                await DrainDispatcher(); Assert.False(progress.IsVisible);
            }
            finally
            {
                catalog.Continue.TrySetResult(new([],[]));try{await refresh;}catch(IOException){} window.Close();
            }
        }
    }
    private static async Task DrainDispatcher()
    {
        var dispatched = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Avalonia.Threading.Dispatcher.UIThread.Post(() => dispatched.SetResult());
        await dispatched.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }
    [AvaloniaFact]
    public async Task HiddenAdvancedSplit_DoesNotHideCategoryInAggregateWorkspace()
    {
        using var service=await Open(); var zone=service.State.Zones.First();
        var path=Path.Combine(_dir,"visible-in-aggregate.pdf"); await File.WriteAllTextAsync(path,"fixture");
        await service.AssignFilesAsync([path],zone.Id);
        await service.SaveWidgetAsync(service.State.ActiveProfile.Id,new(Guid.NewGuid(),WidgetKind.FileBrowser,0,0,500,500,IsVisible:false,ZoneId:zone.Id));
        var context=new UiContext(service,new WindowsFileCatalog());await context.Files.RefreshAsync();
        var window=new Window{Content=new FileWidget(context),Width=900,Height=700};window.Show();
        try { Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(),t=>t.Text=="visible-in-aggregate.pdf"); }
        finally { window.Close(); }
    }
    [AvaloniaFact]
    public async Task GroupedView_RespectsWorkspaceCategoryOrderWithoutChangingMembership()
    {
        using var service=await Open();
        var document=service.State.Zones.Single(z=>z.Name=="文档");var image=service.State.Zones.Single(z=>z.Name=="图像");
        var entries=new[]{("order.pdf",document.Id),("order.png",image.Id)};
        foreach(var (name,id) in entries){var path=Path.Combine(_dir,name);await File.WriteAllTextAsync(path,"fixture");await service.AssignFilesAsync([path],id);}
        var members=service.State.Memberships;
        var profile=service.State.ActiveProfile;
        await service.SaveProfileAsync(profile with {ZoneIds=new[]{image.Id,document.Id}.Concat(profile.ZoneIds.Where(id=>id!=image.Id&&id!=document.Id)).ToArray()});
        var context=new UiContext(service,new FixedCatalog(entries.Select(e=>FileEntry.Create(Path.Combine(_dir,e.Item1),FileSystemEntryKind.File)).ToArray()));await context.Files.RefreshAsync();
        var widget=new FileWidget(context);var window=new Window{Content=widget,Width=900,Height=700};window.Show();
        try
        {
            var categories=widget.GetVisualDescendants().OfType<Expander>().Where(e=>e.Tag is Guid).Select(e=>(Guid)e.Tag!).ToArray();
            Assert.Equal(service.State.ActiveProfile.ZoneIds,categories);
            Assert.Equal(new[]{image.Id,document.Id},categories.Take(2));
            Assert.Contains(service.State.Zones.Single(z=>z.Name=="工程设计").Id,categories);
            Assert.Equal(members,service.State.Memberships);
        }
        finally {window.Close();}
    }
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EmptyCategory_ReceivingFileRestoresBodyAndPersistsExpansionIntent(bool expanded)
    {
        using var service = await Open();
        var path = Path.Combine(_dir, "incoming.fixture");
        await File.WriteAllTextAsync(path, "isolated content");
        var zone = service.State.Zones.Single(z => z.Name == "工程设计");
        var context = new UiContext(service, new FixedCatalog(FileEntry.Create(path, FileSystemEntryKind.File)));
        await context.Files.RefreshAsync();
        var widget = new FileWidget(context);
        var window = new Window { Content = widget, Width = 800, Height = 650 }; window.Show();
        DeskPilot.Desktop.Controls.FileGroupCard Group(Control root) => root.GetVisualDescendants()
            .OfType<DeskPilot.Desktop.Controls.FileGroupCard>().Single(g => Equals(g.Tag, zone.Id));
        try
        {
            var empty = Group(widget);
            Assert.True(Avalonia.Input.DragDrop.GetAllowDrop(empty));
            Assert.False(empty.FindControl<ContentControl>("GroupBody")!.IsVisible);
            empty.Expander.IsExpanded = expanded;
            await widget.FlushAsync();
            await service.AssignFilesAsync([path], zone.Id);
            await context.Files.RefreshAsync();
            await DrainDispatcher();
            var populated = Group(widget);
            Assert.True(populated.FindControl<ContentControl>("GroupBody")!.IsVisible);
            Assert.Equal(expanded, populated.Expander.IsExpanded);
            await widget.FlushAsync();
        }
        finally { window.Close(); }
        var replacement = new FileWidget(context);
        var reopened = new Window { Content = replacement, Width = 800, Height = 650 }; reopened.Show();
        try
        {
            Assert.Equal(expanded, Group(replacement).Expander.IsExpanded);
            Assert.Equal(expanded, !((await new SqliteWorkbenchRepository(new SqliteDatabase(Path.Combine(_dir, "test.db"))).LoadAsync()).ActiveProfile.FileView!.CollapsedZoneIds?.Contains(zone.Id) ?? false));
            Assert.Equal("isolated content", await File.ReadAllTextAsync(path));
        }
        finally { reopened.Close(); }
    }
    [AvaloniaFact]
    public async Task DisabledClassification_ShowsUnassignedFilesInGroupedView()
    {
        using var service=await Open();
        await service.SaveSettingsAsync(service.State.ActiveProfile,false,true,true,false,"Ctrl+Alt+Space",autoClassify:false);
        var path=Path.Combine(_dir,"unassigned.fixture");await File.WriteAllTextAsync(path,"fixture");
        var entry=new FileEntry(NormalizedPath.From(path),FileSystemEntryKind.File);
        var context=new UiContext(service,new FixedCatalog(entry));await context.Files.RefreshAsync();
        var widget=new FileWidget(context);
        var window=new Window{Content=widget,Width=900,Height=700};window.Show();
        try
        {
            Assert.Contains(widget.GetVisualDescendants().OfType<TextBlock>(),t=>t.Text=="unassigned.fixture");
        }
        finally { window.Close(); }
    }
    private sealed class FixedCatalog(params FileEntry[] entries):IFileCatalog
    {
        public Task<CatalogResult> EnumerateAsync(string? directory=null,CancellationToken cancellationToken=default)=>Task.FromResult(new CatalogResult(entries,[]));
        public FileEntry Inspect(string path)=>entries.Single(e=>e.Path==NormalizedPath.From(path));
        public Task OpenAsync(string path,CancellationToken cancellationToken=default)=>Task.CompletedTask;
        public Task RevealAsync(string path,CancellationToken cancellationToken=default)=>Task.CompletedTask;
    }
    [Fact]
    public async Task RealNtfsRename_RefreshPreservesManualCategoryAndTagsWithoutTouchingFileContent()
    {
        using var service=await Open();var folder=Path.Combine(_dir,"rename-fixture");Directory.CreateDirectory(folder);
        var before=Path.Combine(folder,"before.pdf");var after=Path.Combine(folder,"after.txt");await File.WriteAllTextAsync(before,"original content");
        await service.AddZoneAsync("Explicit rename fixture",folder);
        var category=service.State.Zones.Single(z=>z.Name=="图像").Id;
        await service.AssignFilesAsync([before],category);await service.SetFileLabelsAsync(before,["preserved"]);
        var files=new FileWorkspaceService(service,new WindowsFileCatalog());await files.RefreshAsync();
        // The test simulates an external rename of its own fixture; production only updates references.
        File.Move(before,after);await files.RefreshAsync();
        var actual=Assert.Single(files.Files,f=>f.Entry.Path==NormalizedPath.From(after));
        Assert.Equal(category,actual.ZoneId);Assert.Equal(new[]{"preserved"},actual.Tags);
        Assert.DoesNotContain(service.State.Memberships,m=>m.FilePath==NormalizedPath.From(before));
        Assert.Equal("original content",await File.ReadAllTextAsync(after));
        using var reopened=await Open();Assert.Contains(reopened.State.Memberships,m=>m.FilePath==NormalizedPath.From(after)&&m.ZoneId==category&&m.Source==AssignmentSource.Manual);
    }
    [AvaloniaFact]
    public async Task FlushFileView_DrainsEditsMadeWhileStorageIsBusy()
    {
        var db=new SqliteDatabase(Path.Combine(_dir,"view.db"));await db.InitializeAsync();
        var repository=new DelayedViewRepository(new SqliteWorkbenchRepository(db));
        using var service=new WorkbenchService(repository,new SystemClock());await service.InitializeAsync();
        var widget=new FileWidget(new(service,new FixedCatalog()));
        var window=new Window{Content=widget,Width=800,Height=650};window.Show();
        Task? save=null;
        try
        {
            var search=widget.GetVisualDescendants().OfType<TextBox>().Single(t=>t.Name=="FileSearch");
            search.Text="first view";save=widget.FlushAsync();await repository.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            search.Text="last edit during write";repository.Continue.TrySetResult();await save;
            Assert.Equal("last edit during write",(await new SqliteWorkbenchRepository(db).LoadAsync()).ActiveProfile.FileView!.Search);
        }
        finally { repository.Continue.TrySetResult();if(save is not null)await save;window.Close(); }
    }
    private sealed class DelayedViewRepository(IWorkbenchRepository inner):IWorkbenchRepository
    {
        public TaskCompletionSource Entered {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Continue {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task SaveAsync(WorkbenchState state,CancellationToken cancellationToken=default)
        {
            if(state.ActiveProfile.FileView?.Search=="first view" && !Entered.Task.IsCompleted){Entered.TrySetResult();await Continue.Task.WaitAsync(cancellationToken);}
            await inner.SaveAsync(state,cancellationToken);
        }
        public Task<WorkbenchState> LoadAsync(CancellationToken cancellationToken=default)=>inner.LoadAsync(cancellationToken);
        public Task BackupAsync(string path,CancellationToken cancellationToken=default)=>inner.BackupAsync(path,cancellationToken);
        public Task RestoreAsync(string path,CancellationToken cancellationToken=default)=>inner.RestoreAsync(path,cancellationToken);
        public Task ExportConfigurationAsync(string path,CancellationToken cancellationToken=default)=>inner.ExportConfigurationAsync(path,cancellationToken);
        public Task ImportConfigurationAsync(string path,CancellationToken cancellationToken=default)=>inner.ImportConfigurationAsync(path,cancellationToken);
    }
    private sealed class BlockingCatalog:IFileCatalog
    {
        public TaskCompletionSource Entered {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<CatalogResult> Continue {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<CatalogResult> EnumerateAsync(string? directory=null,CancellationToken cancellationToken=default){Entered.TrySetResult();return Continue.Task;}
        public FileEntry Inspect(string path)=>throw new FileNotFoundException();
        public Task OpenAsync(string path,CancellationToken cancellationToken=default)=>Task.CompletedTask;
        public Task RevealAsync(string path,CancellationToken cancellationToken=default)=>Task.CompletedTask;
    }
    public void Dispose(){if(Directory.Exists(_dir))Directory.Delete(_dir,true);}
}
