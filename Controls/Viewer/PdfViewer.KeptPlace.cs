using System.Windows;
using System.Windows.Threading;
using KillerPDF.Services;

namespace KillerPDF.Controls;

// A page edit, undo and redo reload the document, which builds the view again at the top of the page. They hand
// the reader's zoom and place over to that view, so neither is lost each time.
public partial class PdfViewer
{
    // Tops are the page tops of a continuous view, empty in the others.
    internal sealed record ReaderPlace(int Page, Point Offset, double Zoom, double[] Tops);
    private (PdfWorkingDocument Owner, ReaderPlace Place)? _keptPlace;

    /// <summary>The place handed over for the document on screen, until its view has settled.</summary>
    private ReaderPlace? KeptPlace => _keptPlace is { } kept && ReferenceEquals(kept.Owner, _doc) ? kept.Place : null;

    // An undo right after a move can come before the view was built again, when the offsets are not the reader's yet.
    internal ReaderPlace CapturePlace() => KeptPlace ?? new ReaderPlace(_currentPage,
        new Point(PagePreviewPanel.HorizontalOffset, PagePreviewPanel.VerticalOffset), _zoomLevel,
        _viewMode.IsContinuous() ? [.. _continuousTops] : []);

    /// <summary>Call once the replacement document is in place.</summary>
    internal void KeepPlaceThroughReload(ReaderPlace place)
    {
        if (_doc is not { } document) return;
        _keptPlace = (document, place);
        // Every view is built before this runs. SetupContinuousView scrolls a continuous one back itself.
        Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
        {
            if (_keptPlace is not { } kept || !ReferenceEquals(kept.Owner, document)) return;
            bool shown = KeptPlace is not null && !_viewMode.IsContinuous() && _currentPage == place.Page;
            _keptPlace = null;
            if (!shown) return;
            PagePreviewPanel.ScrollToHorizontalOffset(place.Offset.X);
            PagePreviewPanel.ScrollToVerticalOffset(place.Offset.Y);
        });
    }

    private void ScrollContinuousToPlace(ReaderPlace place)
    {
        double offset = place.Zoom > 0 ? place.Offset.Y / place.Zoom : 0;
        PagePreviewPanel.ScrollToVerticalOffset(ContinuousPageLayout.KeepPlace(offset, place.Tops, _continuousTops) * _zoomLevel);
        PagePreviewPanel.ScrollToHorizontalOffset(place.Offset.X);
    }
}
