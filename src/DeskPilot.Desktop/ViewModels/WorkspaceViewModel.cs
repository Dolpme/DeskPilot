using System.ComponentModel;
using DeskPilot.Core.Workspaces;

namespace DeskPilot.Desktop.ViewModels;

public sealed class WorkspaceViewModel : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private WorkbenchState? _state;
    private int _fileCount;
    public string Clock { get; private set; } = "";
    public string Date { get; private set; } = "";
    public string Status { get; private set; } = "本地存储 · 全局文件分类";
    public string Summary => $"{_state?.Tasks.Count(t=>!t.IsCompleted)??0} 项待办 · {_fileCount} 项文件";
    public bool ShowClock => _state?.Document.ShowClock??true;
    private bool Visible(WidgetKind kind)=>_state?.ActiveProfile.Widgets.Any(w=>w.Kind==kind && w.IsVisible && w.NoteId is null)??true;
    public bool TasksVisible=>Visible(WidgetKind.Todo);
    public bool NotesVisible=>Visible(WidgetKind.Notes);
    public bool CalendarVisible=>Visible(WidgetKind.Calendar);
    public bool FilesVisible=>Visible(WidgetKind.FileBrowser);
    public bool DockVisible=>Visible(WidgetKind.AppDock);
    public bool NoVisibleComponents => !TasksVisible && !NotesVisible && !CalendarVisible && !FilesVisible && !DockVisible;
    public void Update(WorkbenchState state,int fileCount)
    {
        _state=state;_fileCount=fileCount;PropertyChanged?.Invoke(this,new(null));
    }
    public void UpdateClock(DateTime now)
    {
        Clock=now.ToString("HH:mm");Date=now.ToString("M月d日 dddd");
        PropertyChanged?.Invoke(this,new(nameof(Clock)));PropertyChanged?.Invoke(this,new(nameof(Date)));
    }
    public void Report(string status){Status=status;PropertyChanged?.Invoke(this,new(nameof(Status)));}
}
