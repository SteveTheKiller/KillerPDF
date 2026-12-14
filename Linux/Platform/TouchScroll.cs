// WPF's PanningMode: one finger scrolls what is under it. The toolkit leaves it to a recognizer in the scroll area's template, and
// the app's own templates have none.
using Avalonia.Controls.Presenters;
using Avalonia.Input.GestureRecognizers;

namespace KillerPDF;

internal static class TouchScroll
{
    internal static void Enable(ScrollViewer viewer)
    {
        if (viewer.IsLoaded) Attach(viewer);
        viewer.TemplateApplied += (_, _) => Attach(viewer);   // a theme with another template starts over
    }

    private static void Attach(ScrollViewer viewer)
    {
        if (viewer.Presenter is not ScrollContentPresenter presenter || presenter.GestureRecognizers.OfType<ScrollGestureRecognizer>().Any()) return;
        var finger = new Finger { IsScrollInertiaEnabled = true };
        finger.Bind(ScrollGestureRecognizer.CanHorizontallyScrollProperty, presenter.GetObservable(ScrollContentPresenter.CanHorizontallyScrollProperty));
        finger.Bind(ScrollGestureRecognizer.CanVerticallyScrollProperty, presenter.GetObservable(ScrollContentPresenter.CanVerticallyScrollProperty));
        presenter.GestureRecognizers.Add(finger);
    }

    // A pen draws and selects, as on Windows. Only a finger scrolls.
    private sealed class Finger : ScrollGestureRecognizer
    {
        protected override void PointerPressed(PointerPressedEventArgs e)
        {
            if (e.Pointer.Type == PointerType.Touch) base.PointerPressed(e);
        }
    }
}
