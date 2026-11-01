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
public sealed class NotesWidget : UserControl, IFlushable
{
    private readonly UiContext _context;
    private readonly Guid? _fixedNote;
    private Guid? _selected;
    private bool _loading;
    private bool _dirty;
    private readonly SemaphoreSlim _flushGate = new(1, 1);
    private StickyNote? _loadedNote;
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(550) };
    private readonly ComboBox _selector = new() { MinWidth = 110, MaxWidth = 230 };
    private readonly TextBox _title = Ui.Named(Ui.Input("便签标题"), "NoteTitleInput");
    private readonly TextBox _text = Ui.Named(Ui.Input("记下想法，内容自动保存…"), "NoteTextInput");
    private readonly ComboBox _color = new() { ItemsSource = new[] { "沙色", "玫瑰", "苔绿", "雾蓝" }, SelectedIndex = 0, Width = 90 };
    private readonly CheckBox _showHidden = new() { Content = "隐藏项", FontSize = 11 };
    private readonly Border _paper;
    private readonly TextBlock _status = Ui.Text("", "muted");
    private sealed record NoteChoice(Guid Id, string Title)
    {
        public override string ToString() => Title;
    }
    public NotesWidget(UiContext context, Guid? noteId = null)
    {
        _context = context;
        _fixedNote = noteId;
        _selected = noteId;
        _text.AcceptsReturn = true;
        _text.TextWrapping = TextWrapping.Wrap;
        _text.VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Top;
        var head = Ui.Row(Ui.Text("便签", "heading"), _selector, Ui.Button("＋", () => context.Run(AddNote), "ghost"));
        var actions = Ui.Row(_color, _showHidden, Ui.Button("独立置顶", () => context.Run(Pin), "ghost"), Ui.Button("隐藏", () => context.Run(Hide), "ghost"), Ui.Button("删除", () => context.Run(Delete), "ghost"));
        var editor = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 8 };
        editor.Children.Add(_title);
        Grid.SetRow(_text, 1);
        editor.Children.Add(_text);
        _paper = new Border { Child = editor, CornerRadius = new CornerRadius(10), Padding = new Thickness(8) };
        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"), RowSpacing = 8 };
        root.Children.Add(head);
        Grid.SetRow(actions, 1);
        root.Children.Add(actions);
        Grid.SetRow(_paper, 2);
        root.Children.Add(_paper);
        Grid.SetRow(_status, 3);
        root.Children.Add(_status);
        Content = root;
        _title.TextChanged += (_, _) => QueueSave();
        _text.TextChanged += (_, _) => QueueSave();
        _color.SelectionChanged += (_, _) => { UpdatePaper(); QueueSave(); };
        _selector.SelectionChanged += async (_, _) => { if (!_loading && _selector.SelectedItem is NoteChoice choice && choice.Id != _selected) await context.Run(async () => { await FlushAsync(); _selected = choice.Id; LoadNote(); }); };
        _showHidden.IsCheckedChanged += (_, _) => Refresh();
        _saveTimer.Tick += async (_, _) => { _saveTimer.Stop(); await context.Run(FlushAsync); };
        Refresh();
    }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _context.Service.Changed += Changed;
    }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _context.Service.Changed -= Changed;
        _saveTimer.Stop();
        base.OnDetachedFromVisualTree(e);
    }
    private void Changed(object? sender, EventArgs e) => Dispatcher.UIThread.Post(Refresh);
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
        _selector.IsVisible = !_fixedNote.HasValue;
        _loading = false;
        LoadNote();
    }
    private void LoadNote()
    {
        _loading = true;
        var note = _context.Service.State.Document.Notes.FirstOrDefault(n => n.Id == _selected);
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
    }
    private void QueueSave()
    {
        if (_loading || !_selected.HasValue)
            return;
        _dirty = true;
        _status.Text = "正在编辑…";
        _saveTimer.Stop();
        _saveTimer.Start();
    }
    private void UpdatePaper() => _paper.Background = new SolidColorBrush(Color.Parse(new[] { "#227E5D34", "#228D4C57", "#225A7148", "#22567183" }[Math.Max(0, _color.SelectedIndex)]));
    public async Task FlushAsync()
    {
        await _flushGate.WaitAsync();
        try
        {
            do
            {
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
            _status.Text = "已自动保存 · " + baseline.UpdatedAt.LocalDateTime.ToString("HH:mm:ss");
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
    private async Task AddNote()
    {
        await FlushAsync();
        var note = new StickyNote(Guid.NewGuid(), "新便签", "", "sand", DateTimeOffset.UtcNow);
        await _context.Service.SaveNoteAsync(note);
        _selected = note.Id;
        Refresh();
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
