using DeskPilot.Application.Services;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using DeskPilot.Core.Workspaces;

namespace DeskPilot.Desktop.Widgets;

public interface IFlushable
{
    Task FlushAsync();
}
public sealed class NotesWidget : UserControl, IFlushable, ICollapsedSummarySource
{
    public string CollapsedSummary => _selected.HasValue
        ? $"{_selector.Items.Count} 张便签 · " + (string.IsNullOrWhiteSpace(_title.Text) ? "未命名便签" : _title.Text)
        : "尚未创建便签";
    public event EventHandler? SummaryChanged;
    private readonly UiContext _context;
    private readonly Guid _profileId;
    private readonly Guid? _fixedNote;
    internal bool CanCreateNote => !_fixedNote.HasValue;
    private Guid? _selected;
    private bool _loading;
    private bool _dirty;
    private Task _creation = Task.CompletedTask;
    private readonly SemaphoreSlim _flushGate = new(1, 1);
    private StickyNote? _loadedNote;
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(550) };
    private readonly ComboBox _selector;
    private readonly TextBox _title;
    private readonly TextBox _text;
    private readonly ComboBox _color;
    private readonly CheckBox _showHidden;
    private readonly Border _paper;
    private readonly Control _actions;
    private readonly Control _editingActions;
    private readonly Control _empty;
    private readonly TextBlock _status;
    private sealed record NoteChoice(Guid Id, string Title)
    {
        public override string ToString() => Title;
    }
    public NotesWidget(UiContext context, Guid? noteId = null)
    {
        _context = context;
        _profileId = context.Service.State.ActiveProfile.Id;
        _fixedNote = noteId;
        _selected = noteId ?? context.Service.State.ActiveProfile.NoteView?.SelectedNoteId;
        var surface=new DeskPilot.Desktop.Views.NotesSurface(); Content=surface;
        _selector=surface.FindControl<ComboBox>("NoteSelector")!;
        _title=surface.FindControl<TextBox>("NoteTitleInput")!; _text=surface.FindControl<TextBox>("NoteTextInput")!;
        _color=surface.FindControl<ComboBox>("NoteColor")!; _color.ItemsSource=new[]{"沙色","玫瑰","苔绿","雾蓝"}; _color.SelectedIndex=0;
        _showHidden=surface.FindControl<CheckBox>("NoteShowHidden")!;
        _showHidden.IsChecked = !noteId.HasValue && context.Service.State.ActiveProfile.NoteView?.ShowHidden == true;
        _paper=surface.FindControl<Border>("NotePaper")!; _actions=surface.FindControl<Expander>("NoteOptions")!;
        _editingActions=surface.FindControl<WrapPanel>("NoteActions")!;
        _showHidden.IsVisible = !_fixedNote.HasValue;
        _empty=surface.FindControl<StackPanel>("NoteEmpty")!; _status=surface.FindControl<TextBlock>("NoteStatus")!;
        ToolTip.SetTip(surface.FindControl<Button>("NoteAdd")!, "Ctrl+Shift+N 新建便签");
        ToolTip.SetTip(surface.FindControl<Button>("NoteCreate")!, "Ctrl+Shift+N 新建便签");
        surface.FindControl<Button>("NoteAdd")!.IsVisible = CanCreateNote;
        surface.FindControl<Button>("NoteCreate")!.IsVisible = CanCreateNote;
        surface.FindControl<Button>("NoteAdd")!.Click+=async(_,_)=>await context.Run(CreateNoteAsync);
        surface.FindControl<Button>("NoteCreate")!.Click+=async(_,_)=>await context.Run(CreateNoteAsync);
        surface.FindControl<Button>("NotePin")!.Click+=async(_,_)=>await context.Run(Pin);
        surface.FindControl<Button>("NoteHide")!.Click+=async(_,_)=>await context.Run(Hide);
        surface.FindControl<Button>("NoteDelete")!.Click+=async(_,_)=>await context.Run(Delete);
        // TextChanged is deferred; observe the value while _loading still guards programmatic loads.
        _title.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) QueueSave(); };
        _text.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) QueueSave(); };
        _color.SelectionChanged += (_, _) => { UpdatePaper(); QueueSave(); };
        _selector.SelectionChanged += async (_, _) => { if (!_loading && _selector.SelectedItem is NoteChoice choice && choice.Id != _selected) await context.Run(async () => { await FlushAsync(); _selected = choice.Id; LoadNote(); }); };
        _showHidden.IsCheckedChanged += (_, _) => Refresh();
        _saveTimer.Tick += async (_, _) => { _saveTimer.Stop(); await context.Run(FlushAsync); };
        Refresh();
    }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _context.Service.ChangedDetailed += Changed;
    }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _context.Service.ChangedDetailed -= Changed;
        _saveTimer.Stop();
        base.OnDetachedFromVisualTree(e);
    }
    private void Changed(object? sender, WorkbenchChangedEventArgs e) { if (e.Includes(WorkbenchArea.Notes)) Dispatcher.UIThread.Post(Refresh); }
    private void Refresh()
    {
        if (_dirty)
            return;
        _loading = true;
        var notes = _context.Service.State.Document.Notes.Where(n => _fixedNote.HasValue ? n.Id == _fixedNote : !n.IsHidden || _showHidden.IsChecked == true).ToArray();
        if (notes.All(n => n.Id != _selected))
            _selected = notes.FirstOrDefault()?.Id;
        var choices = notes.Select(n => new NoteChoice(n.Id, (n.IsHidden ? "◌ " : "") + (string.IsNullOrWhiteSpace(n.Title) ? "未命名" : n.Title))).ToArray();
        _selector.ItemsSource = choices;
        _selector.SelectedItem = choices.FirstOrDefault(n => n.Id == _selected);
        _selector.IsVisible = !_fixedNote.HasValue && notes.Length > 0;
        _loading = false;
        LoadNote();
    }
    private void LoadNote()
    {
        _loading = true;
        var note = _context.Service.State.Document.Notes.FirstOrDefault(n => n.Id == _selected);
        _paper.IsVisible = _editingActions.IsVisible = note is not null;
        _actions.IsVisible = note is not null || (!_fixedNote.HasValue && _context.Service.State.Document.Notes.Any(n => n.IsHidden));
        _empty.IsVisible = note is null;
        _title.IsEnabled = _text.IsEnabled = _color.IsEnabled = note is not null;
        if (_title.Text != (note?.Title ?? ""))
            _title.Text = note?.Title ?? "";
        if (_text.Text != (note?.Text ?? ""))
            _text.Text = note?.Text ?? "";
        _color.SelectedIndex = Array.IndexOf(new[] { "sand", "rose", "moss", "mist" }, note?.Color ?? "sand");
        if (_color.SelectedIndex < 0)
            _color.SelectedIndex = 0;
        _status.Text = note is null ? "点击 ＋ 创建便签。内容保存在本地。" : "已自动保存 · " + note.UpdatedAt.LocalDateTime.ToString("HH:mm:ss");
        UpdatePaper();
        _loading = false;
        _loadedNote = note;
        SummaryChanged?.Invoke(this, EventArgs.Empty);
    }
    private void QueueSave()
    {
        if (_loading || !_selected.HasValue)
            return;
        _dirty = true;
        _status.Text = "正在编辑…";
        SummaryChanged?.Invoke(this, EventArgs.Empty);
        _saveTimer.Stop();
        _saveTimer.Start();
    }
    private void UpdatePaper() => _paper.Background = new SolidColorBrush(Color.Parse(new[] { "#227E5D34", "#228D4C57", "#225A7148", "#22567183" }[Math.Max(0, _color.SelectedIndex)]));
    public async Task FlushAsync()
    {
        var creation = _creation;
        if (!creation.IsCompleted) await creation;
        await FlushEditsAsync();
        if (!_fixedNote.HasValue)
            await _context.Service.SaveNoteViewAsync(_profileId, new(_selected, _showHidden.IsChecked == true));
    }
    private async Task FlushEditsAsync()
    {
        await _flushGate.WaitAsync();
        try
        {
            do
            {
                if (_dirty && (_loadedNote is null || _loadedNote.Id != _selected))
                    throw new InvalidOperationException("便签编辑身份发生变化，尚未保存的内容已保留，请重试。");
                await FlushOnceAsync();
            } while (_dirty && _loadedNote is not null && _context.Service.State.Document.Notes.Any(n => n.Id == _selected));
        }
        finally { _flushGate.Release(); }
    }
    private async Task FlushOnceAsync()
    {
        _saveTimer.Stop();
        if (_selected is not Guid id)
            return;
        var baseline = _loadedNote;
        if (baseline is null || baseline.Id != id)
            return;
        var title = _title.Text ?? "";
        var text = _text.Text ?? "";
        var color = new[] { "sand", "rose", "moss", "mist" }[Math.Max(0, _color.SelectedIndex)];
        if (title == baseline.Title && text == baseline.Text && color == baseline.Color)
        {
            _dirty = false;
            Refresh();
            return;
        }
        var original = _context.Service.State.Document.Notes.FirstOrDefault(n => n.Id == id);
        if (original is null)
            return;
        var updated = original with
        {
            Title = title != baseline.Title ? title : original.Title,
            Text = text != baseline.Text ? text : original.Text,
            Color = color != baseline.Color ? color : original.Color
        };
        if (updated == original)
        {
            _dirty = false;
            Refresh();
            return;
        }
        _dirty = true;
        await _context.Service.SaveNoteAsync(updated);
        _loadedNote = baseline with
        {
            Title = title,
            Text = text,
            Color = color
        };
        if (_selected == id && _title.Text == title && _text.Text == text && new[] { "sand", "rose", "moss", "mist" }[Math.Max(0, _color.SelectedIndex)] == color)
        {
            _dirty = false;
            Refresh();
            _status.Text = "已自动保存 · " + DateTime.Now.ToString("HH:mm:ss");
        }
        else
            QueueSave();
    }
    internal Task CreateNoteAsync()
    {
        if (!CanCreateNote) return Task.CompletedTask;
        if (!_creation.IsCompleted) return _creation;
        _creation = CreateNoteCoreAsync();
        return _creation;
    }
    private async Task CreateNoteCoreAsync()
    {
        await FlushEditsAsync();
        var note = new StickyNote(Guid.NewGuid(), "新便签", "", "sand", DateTimeOffset.UtcNow);
        await _context.Service.SaveNoteAsync(note);
        // Keep edits made to the original note while the new note was being persisted.
        await FlushEditsAsync();
        _selected = note.Id;
        Refresh();
        _text.BringIntoView();
        _text.Focus();
    }
    private async Task Hide()
    {
        await FlushAsync();
        var note = _context.Service.State.Document.Notes.FirstOrDefault(n => n.Id == _selected);
        if (note is not null)
            await _context.Service.SaveNoteAsync(note with
            {
                IsHidden = !note.IsHidden
            });
    }
    private async Task Delete()
    {
        if (_selected is Guid id && await Dialogs.Confirm(_context, "删除便签", "删除这张便签？"))
        {
            _dirty = false;
            await _context.Service.DeleteNoteAsync(id);
            Refresh();
        }
    }
    private async Task Pin()
    {
        await FlushAsync();
        if (_selected is not Guid id)
            return;
        var p = _context.Service.State.ActiveProfile;
        var existing = p.Widgets.FirstOrDefault(w => w.NoteId == id);
        var widget = existing is null ? new WidgetState(Guid.NewGuid(), WidgetKind.Notes, 160, 160, 360, 380, Layer: WindowLayer.Topmost, NoteId: id) : existing with
        {
            IsVisible = true,
            Layer = WindowLayer.Topmost
        };
        await _context.Service.SaveWidgetAsync(p.Id, widget);
        if (_context.SwitchMode is not null)
            await _context.SwitchMode(WorkspaceMode.Floating);
        else
            await _context.Service.SetModeAsync(WorkspaceMode.Floating);
    }
}
