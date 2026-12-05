using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using DeskPilot.Desktop.Widgets;

namespace DeskPilot.Desktop;

/// <summary>Shared keyboard routes for the same components in both presentation modes.</summary>
internal static class WorkspaceKeyboard
{
    public static void Attach(Window window, UiContext context)
    {
        window.KeyDown += async (_, e) =>
        {
            if (e.Handled) return;
            var search = e.Key == Key.F && e.KeyModifiers == KeyModifiers.Control;
            var captureTask = e.Key == Key.T && e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift);
            var captureNote = e.Key == Key.N && e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift);
            var refresh = e.Key == Key.F5 && e.KeyModifiers == KeyModifiers.None;
            if (!search && !captureTask && !captureNote && !refresh) return;
            var widgets = window.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible).ToArray();
            if (search && widgets.OfType<FileWidget>().FirstOrDefault() is { } files)
            {
                e.Handled = true;
                files.FocusSearch();
            }
            else if (refresh && widgets.OfType<FileWidget>().FirstOrDefault() is { } workspace)
            {
                e.Handled = true;
                await context.Run(workspace.RefreshAsync);
            }
            else if (captureTask && widgets.OfType<TaskWidget>().FirstOrDefault() is { } tasks)
            {
                e.Handled = true;
                tasks.FocusQuickAdd();
            }
            else if (captureNote && widgets.OfType<NotesWidget>().FirstOrDefault(n => n.CanCreateNote) is { } notes)
            {
                e.Handled = true;
                await context.Run(notes.CreateNoteAsync);
            }
        };
    }
}
