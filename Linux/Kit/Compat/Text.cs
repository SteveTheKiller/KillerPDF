// Links inside text, and keeping the keyboard inside an open overlay.
using System.Windows.Input;
using System.Windows.Navigation;

namespace System.Windows.Navigation
{
    public sealed class RequestNavigateEventArgs(Uri uri) : RoutedEventArgs { public Uri Uri => uri; }
}
namespace KillerFamily.Compat
{
    /// <summary>WPF's link in a line of text. Avalonia has none, so this is a small text block of its own that sits on the line.</summary>
    public class Hyperlink : TextBlock
    {
        protected override Type StyleKeyOverride => typeof(TextBlock);
        public Uri? NavigateUri { get; set; }
        public event EventHandler<RequestNavigateEventArgs>? RequestNavigate;
        public event EventHandler<RoutedEventArgs>? Click;
        public Hyperlink() { Focusable = true; Cursor = Cursors.Hand; TextDecorations = Avalonia.Media.TextDecorations.Underline; }
        private void Open()
        {
            Click?.Invoke(this, new RoutedEventArgs());
            if (NavigateUri != null) RequestNavigate?.Invoke(this, new(NavigateUri));
        }
        /// <summary>The text around the link keeps the room it once made for it, so new words, as in another language, ask it to measure again.</summary>
        protected override void OnMeasureInvalidated() { base.OnMeasureInvalidated(); (Avalonia.VisualTree.VisualExtensions.GetVisualParent(this) as TextBlock)?.InvalidateMeasure(); }
        protected override Size MeasureOverride(Size available) { var size = base.MeasureOverride(available); SetBaselineOffset(this, TextLayout.Baseline); return size; }
        protected override void OnPointerPressed(PointerPressedEventArgs e) { base.OnPointerPressed(e); if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) { e.Pointer.Capture(this); e.Handled = true; } }
        protected override void OnPointerReleased(PointerReleasedEventArgs e) { base.OnPointerReleased(e); if (e.InitialPressMouseButton == Avalonia.Input.MouseButton.Left && new Rect(Bounds.Size).Contains(e.GetPosition(this))) { e.Handled = true; Open(); } }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; Open(); } else base.OnKeyDown(e); }
    }

    /// <summary>A link or other piece of text that can hold the keyboard in WPF. Here those are controls, so nothing is one.</summary>
    public class FrameworkContentElement : AvaloniaObject { public bool IsEnabled => false; public bool Focusable => false; public AvaloniaObject? Parent => null; }
    /// <summary>WPF's focus event. The source is the element that lost or got the keyboard, which may be a child of the one listening.</summary>
    public sealed class KeyboardFocusChangedEventArgs(FocusChangingEventArgs? e, object? source = null)
    {
        public Avalonia.Input.IInputElement? NewFocus => e?.NewFocusedElement;
        public object? OriginalSource => source ?? e?.Source;
        public bool Handled { get => e?.Canceled ?? false; set { if (value) e?.TryCancel(); } }
    }
    public static class TextExtensions
    {
        extension(Avalonia.Controls.Control e)
        {
            public EventHook<KeyboardFocusChangedEventArgs> PreviewGotKeyboardFocus
            {
                get => new(e, "gettingfocus", handler =>
                {
                    void On(object? s, FocusChangingEventArgs a) => handler(s!, new(a));
                    e.AddHandler(InputElement.GettingFocusEvent, On, RoutingStrategies.Bubble, true); return () => e.RemoveHandler(InputElement.GettingFocusEvent, On);
                });
                set { }
            }
            public EventHook<KeyEventArgs> PreviewKeyUp
            {
                get => new(e, "pkeyup", handler =>
                {
                    void On(object? s, KeyEventArgs a) { Keyboard.Modifiers = HeldKeys.With(a); handler(s!, a); }
                    e.AddHandler(InputElement.KeyUpEvent, On, RoutingStrategies.Tunnel); return () => e.RemoveHandler(InputElement.KeyUpEvent, On);
                });
                set { }
            }
        }
        extension(KeyEventArgs e) { /// <summary>The key was already down: see TrackInput.</summary>
            public bool IsRepeat => Keyboard.Repeating; }
        extension(Keyboard) { public static void Focus(Avalonia.Input.IInputElement? element) => element?.Focus(NavigationMethod.Tab); }
        extension(ScrollViewer viewer) { public void ScrollToTop() => viewer.ScrollToHome(); }
        extension(Avalonia.Application? app) { public void Shutdown() => (app?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.Shutdown(); }
    }
}
