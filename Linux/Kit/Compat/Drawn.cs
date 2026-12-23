// An element that draws itself and takes its own input, as a WPF FrameworkElement subclass does, and the glyph calls it draws with.
using System.Windows.Input;
namespace KillerFamily.Compat
{
    public sealed class SizeChangedInfo { internal static readonly SizeChangedInfo Any = new(); }
    public class DrawnElement : Avalonia.Controls.Control, Avalonia.Rendering.ICustomHitTest
    {
        protected DrawnElement() => AddHandler(KeyDownEvent, (_, e) => { Keyboard.Modifiers = e.KeyModifiers; OnPreviewKeyDown(e); }, RoutingStrategies.Tunnel);
        public sealed override void Render(Avalonia.Media.DrawingContext context) => OnRender(context);
        protected virtual void OnRender(DrawingContext dc) { }

        private double _scale = 1;
        public Transform? LayoutTransform
        {
            get; set
            {
                field = value; _scale = value is ScaleTransform { ScaleX: > 0 } s ? s.ScaleX : 1;
                RenderTransformOrigin = RelativePoint.TopLeft; RenderTransform = _scale == 1 ? null : value;
                InvalidateVisual();
            }
        }
        public double ActualWidth => Bounds.Width / _scale;
        public double ActualHeight => Bounds.Height / _scale;
        bool Avalonia.Rendering.ICustomHitTest.HitTest(Point point) => new Rect(0, 0, ActualWidth, ActualHeight).Contains(point);
        protected override void OnSizeChanged(SizeChangedEventArgs e) { base.OnSizeChanged(e); OnRenderSizeChanged(SizeChangedInfo.Any); }
        protected virtual void OnRenderSizeChanged(SizeChangedInfo info) { }

        public new ContextMenu ContextMenu { get => (ContextMenu)base.ContextMenu!; set => base.ContextMenu = value; }
        protected EventHook<ContextMenuEventArgs> ContextMenuOpening { get => ((Avalonia.Controls.Control)this).ContextMenuOpening; set { } }
        public EventHook<RoutedEventArgs> GotKeyboardFocus { get => ((Avalonia.Controls.Control)this).GotKeyboardFocus; set { } }
        public object? TryFindResource(object key) => WpfExtensions.TryFindResource(this, key) ?? (Avalonia.Application.Current is { } app ? WpfExtensions.TryFindResource(app, key) : null);
        protected Style? FocusVisualStyle { set { } }
        protected new bool IsKeyboardFocusWithin => ((Avalonia.Controls.Control)this).IsKeyboardFocusWithin;
        protected bool IsMouseCaptured => ((Avalonia.Controls.Control)this).IsMouseCaptured;
        protected void CaptureMouse() => ((Avalonia.Controls.Control)this).CaptureMouse();
        protected void ReleaseMouseCapture() => ((Avalonia.Controls.Control)this).ReleaseMouseCapture();

        protected virtual void OnMouseWheel(MouseWheelEventArgs e) { }
        protected virtual void OnMouseDown(MouseButtonEventArgs e) { }
        protected virtual void OnMouseMove(MouseEventArgs e) { }
        protected virtual void OnMouseUp(MouseButtonEventArgs e) { }
        protected virtual void OnPreviewKeyDown(KeyEventArgs e) { }
        protected virtual void OnTextInput(TextCompositionEventArgs e) { }
        protected virtual void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { }
        protected virtual void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { }
        private static MouseButton Which(Avalonia.Input.MouseButton button) => button switch { Avalonia.Input.MouseButton.Right => MouseButton.Right, Avalonia.Input.MouseButton.Middle => MouseButton.Middle, _ => MouseButton.Left };
        protected override void OnPointerWheelChanged(PointerWheelEventArgs e) { Keyboard.Modifiers = e.KeyModifiers; OnMouseWheel(new(e)); base.OnPointerWheelChanged(e); }
        protected override void OnPointerPressed(PointerPressedEventArgs e) { OnMouseDown(new(e, Which(e.GetCurrentPoint(this).Properties.PointerUpdateKind.GetMouseButton()), e.ClickCount)); base.OnPointerPressed(e); }
        protected override void OnPointerMoved(PointerEventArgs e) { OnMouseMove(new(e)); base.OnPointerMoved(e); }
        protected override void OnPointerReleased(PointerReleasedEventArgs e) { OnMouseUp(new(e, Which(e.InitialPressMouseButton), 1)); base.OnPointerReleased(e); }
        protected override void OnTextInput(TextInputEventArgs e) { OnTextInput(new TextCompositionEventArgs(e)); base.OnTextInput(e); }
        protected override void OnGotFocus(FocusChangedEventArgs e) { base.OnGotFocus(e); OnGotKeyboardFocus(new(null)); }
        protected override void OnLostFocus(FocusChangedEventArgs e) { base.OnLostFocus(e); OnLostKeyboardFocus(new(null)); }
    }
}
namespace System.Windows.Input
{
    public sealed class TextCompositionEventArgs(TextInputEventArgs e) { public string? Text => e.Text; public bool Handled { get => e.Handled; set => e.Handled = value; } }
    /// <summary>Nothing here re-asks whether a command is available on its own, so there is nothing to nudge.</summary>
    public static class CommandManager { public static void InvalidateRequerySuggested() { } }
}
namespace System.Media { public sealed class SystemSounds { public static SystemSounds Beep { get; } = new(); public static SystemSounds Asterisk => Beep; /// <summary>Linux desktops have no common alert sound call.</summary>
    public void Play() { } } }
namespace System.Windows.Media
{
    /// <summary>A row of glyphs placed cell by cell, taking WPF's arguments.</summary>
    public sealed class GlyphRun
    {
        internal Avalonia.Media.GlyphRun Run { get; }
        // The arguments Avalonia has no use for are only here so the shared files can pass what WPF needs.
        public GlyphRun(GlyphTypeface face, int bidi, bool sideways, double size, float pixelsPerDip, IList<ushort> glyphs, Point origin, IList<double> widths,
            object? offsets, object? characters, object? device, object? clusters, object? carets, object? language)
            => Run = new(face, size, new string(' ', glyphs.Count).AsMemory(),
                glyphs.Select((g, i) => new Avalonia.Media.TextFormatting.GlyphInfo(g, i, widths[i])).ToArray(), origin, bidi);
    }
    public static class Fonts { public static IReadOnlyList<FontFamily> SystemFontFamilies { get; } = [.. FontManager.Current.SystemFonts]; }
    public readonly struct Advances(GlyphTypeface face) { /// <summary>As a share of the font size, WPF's unit.</summary>
        public double this[ushort glyph] => face.TryGetHorizontalGlyphAdvance(glyph, out ushort advance) ? advance / (double)face.Metrics.DesignEmHeight : 0; }
    public static class GlyphExtensions
    {
        extension(GlyphTypeface face)
        {
            public Advances AdvanceWidths => new(face);
            public double Baseline => Math.Abs(face.Metrics.Ascent) / (double)face.Metrics.DesignEmHeight;
            public double Height => (Math.Abs(face.Metrics.Ascent) + Math.Abs(face.Metrics.Descent)) / (double)face.Metrics.DesignEmHeight;
        }
        public static bool TryGetValue(this Avalonia.Media.Fonts.Tables.Cmap.CharacterToGlyphMap map, int character, out ushort glyph) => map.TryGetGlyph(character, out glyph);
    }
}
namespace System.Windows.Media { public sealed class DoubleCollection : List<double>; }
