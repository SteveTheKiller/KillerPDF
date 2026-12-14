// WPF's PanningMode: one finger scrolls what is under it. The toolkit leaves it to a recognizer in the scroll area's template, and
// the app's own templates have none.
using Avalonia.Controls.Presenters;
using Avalonia.Input.GestureRecognizers;

namespace KillerPDF;

internal static class TouchScroll
{
    /// <param name="busy">Whether the press took hold of something, which then follows the finger in place of the scrolling.</param>
    /// <param name="begins">Called when the scrolling takes the finger over.</param>
    internal static void Enable(ScrollViewer viewer, Func<bool>? busy = null, Action? begins = null)
    {
        if (viewer.IsLoaded) Attach(viewer, busy);
        viewer.TemplateApplied += (_, _) => Attach(viewer, busy);   // a theme with another template starts over
        if (begins is null) return;
        int? current = null;
        viewer.AddHandler(InputElement.ScrollGestureEvent, (_, e) => { if (current != e.Id) { current = e.Id; begins(); } }, handledEventsToo: true);
    }

    private static void Attach(ScrollViewer viewer, Func<bool>? busy)
    {
        if (viewer.Presenter is not ScrollContentPresenter presenter || presenter.GestureRecognizers.OfType<ScrollGestureRecognizer>().Any()) return;
        presenter.Background ??= Brushes.Transparent;   // or a touch beside the page falls through it
        var finger = new Finger(busy) { IsScrollInertiaEnabled = true };
        finger.Bind(ScrollGestureRecognizer.CanHorizontallyScrollProperty, presenter.GetObservable(ScrollContentPresenter.CanHorizontallyScrollProperty));
        finger.Bind(ScrollGestureRecognizer.CanVerticallyScrollProperty, presenter.GetObservable(ScrollContentPresenter.CanVerticallyScrollProperty));
        presenter.GestureRecognizers.Add(finger);
    }

    // A pen draws and selects, as on Windows. Only a finger scrolls.
    private sealed class Finger(Func<bool>? busy) : ScrollGestureRecognizer
    {
        protected override void PointerPressed(PointerPressedEventArgs e)
        {
            if (e.Pointer.Type == PointerType.Touch) base.PointerPressed(e);
        }

        protected override void PointerMoved(PointerEventArgs e)
        {
            if (busy?.Invoke() != true) base.PointerMoved(e);
        }
    }
}
