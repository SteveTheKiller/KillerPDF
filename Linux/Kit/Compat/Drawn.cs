// An element that draws itself and takes its own input, as a WPF FrameworkElement subclass does, and the glyph calls it draws with.
using System.Windows.Input;
namespace KillerFamily.Compat
{
    public sealed class SizeChangedInfo { internal static readonly SizeChangedInfo Any = new(); }
    public class DrawnElement : Avalonia.Controls.Control, Avalonia.Rendering.ICustomHitTest
    {
        protected DrawnElement() => AddHandler(KeyDownEvent, (_, e) => { Keyboard.Modifiers = HeldKeys.With(e); OnPreviewKeyDown(e); }, RoutingStrategies.Tunnel);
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
        protected Style? FocusVisualStyle { set => Wpf.SetNoRing(this, value is null); }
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

    public enum ArrowWay { Up, Down, Left, Right }
    /// <summary>The arrow on 98SE's scroll buttons (ScrollBar.axaml.txt), Marlett's on Windows: 1, 3 and 5 pixels at 100%. It fills the
    /// button's 16 units and is drawn in whole pixels at any display scale and app size, so it's sharp at all of them.</summary>
    public sealed class ScrollArrow : DrawnElement
    {
        public static readonly StyledProperty<IBrush?> FillProperty = AvaloniaProperty.Register<ScrollArrow, IBrush?>(nameof(Fill));
        static ScrollArrow() => AffectsRender<ScrollArrow>(FillProperty);
        public IBrush? Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }
        public ArrowWay Way { get; set; }

        private (double X, double Y, double Unit) _drawn;
        public ScrollArrow()
        {
            IsHitTestVisible = false;
            // The bar moves with the window's size without this being laid out again.
            LayoutUpdated += (_, _) => { if (IsEffectivelyVisible && !At().Equals(_drawn)) InvalidateVisual(); };
        }

        /// <summary>Where this starts on the screen, in pixels, and how many of them one of its units is.</summary>
        private (double X, double Y, double Unit) At()
        {
            if (TopLevel.GetTopLevel(this) is not { } top || Avalonia.VisualExtensions.TransformToVisual(this, top) is not { } there) return default;
            double unit = Math.Abs(there.M11) * top.RenderScaling, way = there.M11 < 0 ? -1 : 1;
            return (Math.Round(there.M31 * top.RenderScaling * way, 3), Math.Round(there.M32 * top.RenderScaling, 3), Math.Round(unit, 5));
        }

        protected override void OnRender(DrawingContext dc)
        {
            _drawn = At();
            var (x, y, unit) = _drawn;
            if (!(unit > 0) || Fill == null) return;
            // Pixels counted from the button's corner: the arrow's middle, its flat side, and how many rows it has.
            int middle = (int)Math.Floor(7.5 * unit), rows = Math.Max(1, (int)Math.Round(3 * unit));
            int flat = (int)Math.Round((Way switch { ArrowWay.Left => 9, ArrowWay.Right => 7, _ => 8 }) * unit);
            double left = Math.Round(x) - x, top = Math.Round(y) - y;
            for (int row = 0; row < rows; row++)
            {
                int half = rows - 1 - row, along = Way is ArrowWay.Up or ArrowWay.Left ? flat - 1 - row : flat + row;
                var line = Way is ArrowWay.Up or ArrowWay.Down ? new Rect(middle - half, along, 2 * half + 1, 1) : new Rect(along, middle - half, 1, 2 * half + 1);
                dc.DrawRectangle(Fill, null, new Rect((left + line.X) / unit, (top + line.Y) / unit, line.Width / unit, line.Height / unit));
            }
        }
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
