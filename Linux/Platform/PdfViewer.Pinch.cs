// Two fingers zoom the page. The zooming is Controls/Viewer/PdfViewer.Zoom.cs, and this hands it the toolkit's gesture as WPF would.
namespace KillerPDF.Controls;

public partial class PdfViewer
{
    internal void FollowPinch()
    {
        double last = 1;
        bool begun = false;
        TouchScroll.Enable(PagePreviewPanel);
        PagePreviewPanel.GestureRecognizers.Add(new PinchGestureRecognizer());
        PagePreviewPanel.AddHandler(PinchEvent, (_, e) =>
        {
            if (!begun) { begun = true; last = 1; PagePreview_ManipulationStarting(this, new()); }
            if (last > 0 && e.Scale > 0) PagePreview_ManipulationDelta(this, new(e.Scale / last, e.ScaleOrigin));
            last = e.Scale;
            e.Handled = true;
        });
        PagePreviewPanel.AddHandler(PinchEndedEvent, (_, _) =>
        {
            if (!begun) return;   // one finger lifting
            begun = false;
            PagePreview_ManipulationCompleted(this, new());
        });
    }
}
