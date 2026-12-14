namespace KillerPDF.Services;

/// <summary>How wide the two panes of a split open.</summary>
internal static class PaneWidths
{
    /// <summary>Equal panes out of what pane A has plus what the window grew, when the window could not grow
    /// by pane A's full width.</summary>
    internal static (double A, double B) Even(double paneA, double grown, double gutter, double minimum)
    {
        double shared = paneA + grown - gutter;
        double a = Math.Max(minimum, shared / 2);
        return (a, Math.Max(minimum, shared - a));
    }
}
