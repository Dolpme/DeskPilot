namespace DeskPilot.Desktop;

/// <summary>Presentation snapshot of the current widget view; never performs I/O.</summary>
public interface ICollapsedSummarySource
{
    string CollapsedSummary { get; }
    event EventHandler? SummaryChanged;
}
