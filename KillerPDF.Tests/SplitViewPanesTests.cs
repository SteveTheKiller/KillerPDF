using System;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>Two documents side by side: how wide the panes open, and which one the window describes.</summary>
public sealed class SplitViewPanesTests
{
    // A 1098 wide pane in a window with room to grow 640: 1738 to share, less the 4 wide gutter.
    [Fact]
    public void WhatTheWindowGrewIsSharedByBothPanes()
        => Assert.Equal((867.0, 867.0), PaneWidths.Even(paneA: 1098, grown: 640, gutter: 4, minimum: 300));

    [Fact]
    public void AWindowThatCannotGrowIsSplitInHalf()
        => Assert.Equal((598.0, 598.0), PaneWidths.Even(paneA: 1200, grown: 0, gutter: 4, minimum: 300));

    [Fact]
    public void NeitherPaneOpensNarrowerThanItsMinimum()
        => Assert.Equal((300.0, 300.0), PaneWidths.Even(paneA: 400, grown: 0, gutter: 4, minimum: 300));

    // Drawing a document writes the title, page list, outline and page count.
    [Fact]
    public void ThePaneATabWasDraggedToIsDrawnLast()
    {
        string move = ShellSource.Between(ShellSource.Read("Shell", "PaneDrag.cs"), "internal void MoveTabToPane(", "source.CleanupTabTransforms();");
        int source = move.IndexOf("source.WithOwnSession(source.RenderActiveSessionExt);", StringComparison.Ordinal);
        int target = move.IndexOf("else target.RenderActiveSessionExt();", StringComparison.Ordinal);
        Assert.True(source >= 0 && target > source, "The window is left describing the pane the tab came from.");
    }

    [Fact]
    public void AFocusedPaneNamesItsOwnPageInTheFooter()
    {
        string focus = ShellSource.Between(ShellSource.Read("Shell", "SplitPane.cs"), "UpdateStampIndicator();", "// No render here.");
        Assert.Contains("if (!_comparisonActive) pane.PresentPageStatusExt();", focus);
        Assert.Contains("pane.StartRerenderTimer();", focus);

        string footer = ShellSource.Between(ShellSource.Read("Controls", "Viewer", "PdfViewer.Native.cs"), "private void PresentCurrentPageStatus(", "SetStatus(");
        Assert.Contains("_inOwnSessionScope", footer);
    }

    // The layout runs after the jump and starts at the page it finds, so the page is set before it.
    [Fact]
    public void EndingAComparisonSetsThePageBeforeTheViewIsLaidOut()
    {
        string restore = ShellSource.Between(ShellSource.Read("Controls", "Viewer", "PdfViewer.Api.cs"), "internal void RestoreComparisonViewStateExt(", "_fitMode = state.Fit;");
        int page = restore.IndexOf("_currentPage = page;", StringComparison.Ordinal);
        Assert.True(page >= 0 && restore.IndexOf("ApplyViewMode(", StringComparison.Ordinal) > page, "The view is laid out at the page the comparison ended on.");
    }

    [Fact]
    public void StepsBetweenDifferencesScrollToThem()
        => Assert.Contains("ActiveViewer.BringDifferenceIntoViewExt(",
            ShellSource.Between(ShellSource.Read("Shell", "PdfComparison.cs"), "private void ShowSelectedComparisonRegion()", "private void SetComparisonRegions("));
}
