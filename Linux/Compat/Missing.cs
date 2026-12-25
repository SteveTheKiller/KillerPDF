// Members and types the viewer uses that KillerScan never needed.
global using Image = KillerFamily.Compat.Image;
global using Canvas = KillerFamily.Compat.Canvas;
global using AutomationEvents = System.Windows.Automation.Peers.AutomationEvents;
global using AutomationPeer = System.Windows.Automation.Peers.AutomationPeer;
global using AutomationControlType = System.Windows.Automation.Peers.AutomationControlType;
global using HwndSource = System.Windows.Interop.HwndSource;
global using MenuItemAutomationPeer = System.Windows.Automation.Peers.MenuItemAutomationPeer;
global using UIElementAutomationPeer = System.Windows.Automation.Peers.UIElementAutomationPeer;
global using BitmapCacheOption = System.Windows.Media.Imaging.BitmapCacheOption;
global using BitmapCreateOptions = System.Windows.Media.Imaging.BitmapCreateOptions;
global using BitmapDecoder = System.Windows.Media.Imaging.BitmapDecoder;
global using BitmapFrame = System.Windows.Media.Imaging.BitmapFrame;
global using DragStartedEventArgs = Avalonia.Input.VectorEventArgs;
global using DataFormats = KillerFamily.Compat.DataFormats;
global using DataObject = KillerFamily.Compat.DataObject;
global using LayoutInformation = KillerFamily.Compat.LayoutInformation;
global using MultiBinding = System.Windows.Data.MultiBinding;
global using PolyLineSegment = KillerFamily.Compat.PolyLineSegment;
global using PngBitmapEncoder = System.Windows.Media.Imaging.PngBitmapEncoder;
global using RelativeSource = System.Windows.Data.RelativeSource;
global using RelativeSourceMode = System.Windows.Data.RelativeSourceMode;
global using RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior;
global using Setter = KillerFamily.Compat.Setter;
global using TextBlockAutomationPeer = KillerFamily.Compat.ElementPeer;
global using IInvokeProvider = Avalonia.Automation.Provider.IInvokeProvider;
global using Visual3D = System.Windows.Media.Media3D.Visual3D;
using System.Windows;
using Avalonia.VisualTree;

namespace System.IO { /// <summary>WPF's name for a picture whose content is broken.</summary>
    public class FileFormatException(string message) : FormatException(message); }
namespace System.Windows.Media.Media3D { /// <summary>Nothing here draws in 3D; the shared walk up the tree only asks.</summary>
    public abstract class Visual3D : Avalonia.AvaloniaObject; }
namespace System.Windows.Automation
{
    public class ElementNotEnabledException : InvalidOperationException;
    public static class TogglePatternIdentifiers { public static readonly object ToggleStateProperty = new(); }
    public static class SelectionItemPatternIdentifiers { public static readonly object IsSelectedProperty = new(); }
}
namespace KillerFamily.Compat
{
    /// <summary>WPF's element peer as one of Avalonia's own (Kit/Compat/Elements.cs).</summary>
    public class ElementPeer(Avalonia.Controls.Control owner) : Avalonia.Automation.Peers.ControlAutomationPeer(owner)
    {
        /// <summary>Avalonia finds a pattern by the interfaces a peer implements; this one is only asked by the peers themselves.</summary>
        public virtual object? GetPattern(System.Windows.Automation.Peers.PatternInterface pattern) => null;
    }
    public enum KernelType { Gaussian, Box }
    public enum RenderingBias { Performance, Quality }
    public static class DataFormats { public const string UnicodeText = "UnicodeText"; }
    public static class SystemColors
    {
        // WPF's own controls look these up; Avalonia's never do, so the keys only need to differ.
        public static readonly object HighlightBrushKey = "SystemHighlight", HighlightTextBrushKey = "SystemHighlightText", InactiveSelectionHighlightBrushKey = "SystemInactiveHighlight", InactiveSelectionHighlightTextBrushKey = "SystemInactiveHighlightText";
        public static IBrush HighlightBrush => new SolidColorBrush(Color.FromRgb(0, 120, 215));
    }
    public static class SystemFonts { public static FontFamily MessageFontFamily => FontFamily.Default; }
    public static class LayoutInformation
    {
        /// <summary>The room the panel gave the element, margin and all.</summary>
        public static Rect GetLayoutSlot(Avalonia.Controls.Control e) => e.Bounds.Inflate(e.Margin);
    }
    public static class ClipboardPictures
    {
        extension(Clipboard)
        {
            public static bool ContainsImage() => Wait(board => Avalonia.Input.Platform.ClipboardExtensions.GetDataFormatsAsync(board))?.Contains(Avalonia.Input.DataFormat.Bitmap) == true;
            public static BitmapSource? GetImage() => Wait(board => Avalonia.Input.Platform.ClipboardExtensions.TryGetBitmapAsync(board));
        }
        /// <summary>A number that changes when other text, or another kind of thing, is copied.</summary>
        public static uint Fingerprint()
        {
            var kinds = Wait(board => Avalonia.Input.Platform.ClipboardExtensions.GetDataFormatsAsync(board));
            if (kinds is not { Count: > 0 }) return 0;
            string text = kinds.Contains(Avalonia.Input.DataFormat.Text) ? Clipboard.GetText() : "";
            return (uint)HashCode.Combine(text, string.Join('|', kinds.Select(kind => kind.ToString()).Order()));
        }
        /// <summary>Other programs answer in their own time, so this waits up to two seconds, with the window still running.</summary>
        private static T? Wait<T>(Func<Avalonia.Input.Platform.IClipboard, Task<T>> ask) where T : class?
        {
            if (Avalonia.Application.Current?.MainWindow?.Clipboard is not { } board) return null;
            var asked = ask(board);
            var frame = new Avalonia.Threading.DispatcherFrame();
            _ = Task.WhenAny(asked, Task.Delay(2000)).ContinueWith(_ => frame.Continue = false);
            if (!asked.IsCompleted) Avalonia.Threading.Dispatcher.UIThread.PushFrame(frame);
            return asked.IsCompletedSuccessfully ? asked.Result : null;
        }
    }
    /// <summary>What goes along with copied text. The toolkit puts the text itself on the clipboard, and the rest stays in the app,
    /// which is the only one that reads it.</summary>
    public sealed class DataObject
    {
        private static DataObject? _copied;
        private readonly Dictionary<string, object> _data = [];
        public void SetData(string format, object data) => _data[format] = data;
        public object? GetData(string format) => _data.GetValueOrDefault(format);
        public static void AddCopyingHandler(Avalonia.Controls.TextBox box, Action<object, DataObjectEventArgs> handler)
        {
            void Copy(object? _, RoutedEventArgs __) => handler(box, new(_copied = new()));
            box.CopyingToClipboard += Copy;
            box.CuttingToClipboard += Copy;
        }
        public static void AddPastingHandler(Avalonia.Controls.TextBox box, Action<object, DataObjectEventArgs> handler) => box.PastingFromClipboard += (_, _) =>
        {
            if (_copied is not { } copied) return;
            copied.SetData(DataFormats.UnicodeText, Clipboard.GetText());
            handler(box, new(copied));
        };
    }
    public sealed class DataObjectEventArgs(DataObject data) : EventArgs { public DataObject DataObject { get; } = data; }

    /// <summary>Text that never breaks inside a word: one too long for its line is cut short instead. The toolkit's own control
    /// breaks it when the text is trimmed, though its layout does not, so this builds that layout. Letters may stand past the last line.</summary>
    public sealed class WholeWordText : TextBlock
    {
        private Size _room;
        public WholeWordText() => ClipToBounds = false;
        protected override Type StyleKeyOverride => typeof(TextBlock);
        protected override Size MeasureOverride(Size availableSize) { _room = availableSize.Deflate(Padding); return base.MeasureOverride(availableSize); }
        protected override Size ArrangeOverride(Size finalSize) { _room = finalSize.Deflate(Padding); return base.ArrangeOverride(finalSize); }
        protected override Avalonia.Media.TextFormatting.TextLayout CreateTextLayout(string? text) => new(text, new Typeface(FontFamily, FontStyle, FontWeight, FontStretch),
            FontSize, Foreground, TextAlignment, TextWrapping, TextTrimming, TextDecorations, FlowDirection, _room.Width, _room.Height, LineHeight, LetterSpacing, MaxLines);
    }

    /// <summary>One character's shift. The viewer spaces letters with a growing row of these; Avalonia spaces them itself.</summary>
    public sealed class TextEffect { public int PositionStart { get; set; } public int PositionCount { get; set; } public TranslateTransform? Transform { get; set; } }
    public sealed class TextEffectCollection : List<TextEffect>
    {
        public static readonly AttachedProperty<TextEffectCollection?> Property = AvaloniaProperty.RegisterAttached<Wpf, TextBlock, TextEffectCollection?>("TextEffects");
        static TextEffectCollection() => Property.Changed.AddClassHandler<TextBlock>((text, e) => text.LetterSpacing = e.NewValue is TextEffectCollection all ? all.Step() : 0);
        private double Step()
        {
            for (int i = 1; i < Count; i++) if (this[i].Transform!.X != 0) return this[i].Transform!.X - this[i - 1].Transform!.X;
            return 0;
        }
    }

    /// <summary>The values WPF changes in place, and gradient ends, which carry their unit here. The translator calls these.</summary>
    public static class GradientPoint
    {
        public static RelativePoint At(double x, double y) => new(x, y, RelativeUnit.Relative);
        public static RelativePoint Px(double x, double y) => new(x, y, RelativeUnit.Absolute);
        public static LinearGradientBrush Down(Color top, Color bottom) => new() { StartPoint = At(0, 0), EndPoint = At(0, 1), GradientStops = { new(top, 0), new(bottom, 1) } };
        public static LinearGradientBrush Along(Color left, Color right) => new() { StartPoint = At(0, 0), EndPoint = At(1, 0), GradientStops = { new(left, 0), new(right, 1) } };
        /// <summary>Left to right, or turned clockwise by an angle as WPF's brush takes it. Only level sweeps are used.</summary>
        public static LinearGradientBrush Sweep(IEnumerable<GradientStop> stops, double _)
        {
            var brush = new LinearGradientBrush { StartPoint = At(0, 0), EndPoint = At(1, 0) };
            brush.GradientStops.AddRange(stops);
            return brush;
        }
        public static MatrixTransform Matrix(double a, double b, double c, double d, double x, double y) => new(new Avalonia.Matrix(a, b, c, d, x, y));
        public static Rect Intersect(Rect a, Rect b) => a.WpfIntersect(b);
        public static Rect Transform(Rect rect, Avalonia.Matrix by) => rect.IsEmpty ? rect : rect.TransformToAABB(by);
        public static Rect Offset(Rect rect, Vector by) => rect.Translate(by);
        public static Point Across(Visual from, Visual to, Point at) => to.PointToClient(from.PointToScreen(at));

        public static Rect WpfInflate(this Rect rect, double x, double y)
        {
            double width = rect.Width + 2 * x, height = rect.Height + 2 * y;
            return width < 0 || height < 0 ? Rect.Empty : new(rect.X - x, rect.Y - y, width, height);
        }
        public static Rect WpfOffset(this Rect rect, double x, double y) => rect.Translate(new(x, y));
        public static Rect WpfOffset(this Rect rect, Vector by) => rect.Translate(by);
        public static Point WpfOffset(this Point point, double x, double y) => new(point.X + x, point.Y + y);
        public static Rect WpfUnion(this Rect rect, Rect other) => rect.IsEmpty ? other : other.IsEmpty ? rect : rect.Union(other);
        /// <summary>WPF counts touching edges as a meeting of no size, not as none.</summary>
        public static Rect WpfIntersect(this Rect a, Rect b)
        {
            double left = Math.Max(a.Left, b.Left), top = Math.Max(a.Top, b.Top), right = Math.Min(a.Right, b.Right), bottom = Math.Min(a.Bottom, b.Bottom);
            return a.IsEmpty || b.IsEmpty || right < left || bottom < top ? Rect.Empty : new(left, top, right - left, bottom - top);
        }
        public static Vector WpfNormalize(this Vector vector) => vector.Length is var length && length > 0 ? vector / length : vector;
    }

    /// <summary>Straight BGRA, the layout the shared code reads and writes.</summary>
    public static class Pixels
    {
        /// <summary>True when every pixel's alpha is full.</summary>
        public static bool Solid(ReadOnlySpan<byte> bgra)
        {
            var pixels = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(bgra);
            while (pixels.Length >= System.Numerics.Vector<uint>.Count)
            {
                if (!System.Numerics.Vector.GreaterThanOrEqualAll(new System.Numerics.Vector<uint>(pixels), new System.Numerics.Vector<uint>(0xFF000000))) return false;
                pixels = pixels[System.Numerics.Vector<uint>.Count..];
            }
            foreach (uint pixel in pixels) if (pixel < 0xFF000000) return false;
            return true;
        }
        /// <summary>The pixels as a picture.</summary>
        public static BitmapSource Picture(byte[] bgra, int width, int height)
        {
            var made = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);
            made.WritePixels(new Int32Rect(0, 0, width, height), bgra, width * 4, 0);
            return made;
        }
        public static byte[] ToBgra(byte[] from, int width, int height, int stride, PixelFormats format)
        {
            byte[] made = new byte[width * height * 4];
            int step = format == PixelFormats.Gray8 ? 1 : 3;
            for (int y = 0, to = 0; y < height; y++)
                for (int x = 0, at = y * stride; x < width; x++, at += step, to += 4)
                {
                    (made[to], made[to + 1], made[to + 2]) = step == 1 ? (from[at], from[at], from[at]) : (from[at + 2], from[at + 1], from[at]);
                    made[to + 3] = 255;
                }
            return made;
        }
        internal static unsafe void Read(BitmapSource from, Int32Rect area, Span<byte> to, int stride, int offset)
        {
            if (area == default) area = new(0, 0, from.PixelSize.Width, from.PixelSize.Height);
            fixed (byte* at = to) from.CopyPixels(new PixelRect(area.X, area.Y, area.Width, area.Height), (nint)(at + offset), to.Length - offset, stride);
        }
    }
    public sealed class FormatConvertedBitmap : Avalonia.Media.Imaging.WriteableBitmap
    {
        private readonly bool _gray;
        public FormatConvertedBitmap(BitmapSource source, PixelFormats format, object? palette, double threshold)
            : base(source.PixelSize, source.Dpi, Avalonia.Platform.PixelFormats.Bgra8888, format == PixelFormats.Pbgra32 ? Avalonia.Platform.AlphaFormat.Premul : Avalonia.Platform.AlphaFormat.Unpremul)
        {
            using var to = Lock();
            source.CopyPixels(to);
            _gray = format == PixelFormats.Gray8;
            if (!_gray) return;
            unsafe
            {
                for (int y = 0; y < to.Size.Height; y++)
                {
                    byte* row = (byte*)to.Address + y * to.RowBytes;
                    for (int x = 0; x < to.Size.Width; x++, row += 4) row[0] = row[1] = row[2] = (byte)((row[2] * 299 + row[1] * 587 + row[0] * 114 + 500) / 1000);
                }
            }
        }
    }
    /// <summary>A picture turned by quarter turns, mirrored or resized.</summary>
    public sealed class TransformedBitmap(BitmapSource source, Transform transform)
    {
        private readonly BitmapSource _made = Make(source, transform.Value);
        public int PixelWidth => _made.PixelSize.Width;
        public int PixelHeight => _made.PixelSize.Height;
        public void CopyPixels(byte[] to, int stride, int offset) => _made.CopyPixels(to, stride, offset);
        public void Freeze() { }
        public static implicit operator BitmapSource(TransformedBitmap bitmap) => bitmap._made;
        private static BitmapSource Make(BitmapSource source, Avalonia.Matrix matrix)
        {
            var box = new Rect(0, 0, source.PixelSize.Width, source.PixelSize.Height).TransformToAABB(matrix);
            var size = new PixelSize(Math.Max(1, (int)Math.Round(box.Width)), Math.Max(1, (int)Math.Round(box.Height)));
            var made = new Avalonia.Media.Imaging.RenderTargetBitmap(size);
            using var dc = made.CreateDrawingContext();
            using (dc.PushRenderOptions(new() { BitmapInterpolationMode = Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality }))
            using (dc.PushTransform(matrix * Avalonia.Matrix.CreateTranslation(-box.X, -box.Y)))
                dc.DrawImage(source, source.PixelArea, new Rect(0, 0, source.PixelSize.Width, source.PixelSize.Height));
            return made;
        }
    }

    public static class ViewerExtensions
    {
        extension(Avalonia.Media.Imaging.Bitmap bitmap)
        {
            public int PixelWidth => bitmap.PixelSize.Width;
            public int PixelHeight => bitmap.PixelSize.Height;
            public double DpiX => bitmap.Dpi.X;
            public double DpiY => bitmap.Dpi.Y;
            public double Width => bitmap.Size.Width;
            public double Height => bitmap.Size.Height;
            public bool IsFrozen => true;
            public bool CanFreeze => true;
            public bool CheckAccess() => true;
            public Dispatcher Dispatcher => Avalonia.Threading.Dispatcher.UIThread;
            /// <summary>The layout and alpha together, which is what WPF's Format says.</summary>
            public PixelFormats PixelLayout => bitmap.Format == Avalonia.Platform.PixelFormats.Bgra8888
                ? bitmap.AlphaFormat switch { Avalonia.Platform.AlphaFormat.Unpremul => PixelFormats.Bgra32, Avalonia.Platform.AlphaFormat.Opaque => PixelFormats.Bgra32, _ => PixelFormats.Pbgra32 } : PixelFormats.Other;
            public void CopyPixels(byte[] to, int stride, int offset) => Pixels.Read(bitmap, default, to, stride, offset);
            public void CopyPixels(Int32Rect area, int[] to, int stride, int offset) => Pixels.Read(bitmap, area, System.Runtime.InteropServices.MemoryMarshal.AsBytes(to.AsSpan()), stride, offset);
            public void CopyPixels(Int32Rect area, byte[] to, int stride, int offset) => Pixels.Read(bitmap, area, to, stride, offset);
        }
        extension(Avalonia.Controls.Control element)
        {
            public object FindResource(object key) => WpfExtensions.TryFindResource(element, key) ?? throw new KeyNotFoundException(key.ToString());
            /// <summary>The innermost cursor wins here, so a child's own cursor is not overridden.</summary>
            public bool ForceCursor { get => false; set { } }
            public void SetBinding(AvaloniaProperty property, MultiBinding binding) => BindingOperations.SetBinding(element, property, binding);
            public EventHook<EventArgs> LostKeyboardFocus
            {
                get => new(element, "keylost", handler =>
                {
                    void On(object? s, FocusChangedEventArgs e) => handler(s!, e);
                    element.LostFocus += On; return () => element.LostFocus -= On;
                });
                set { }
            }
            public EventHook<EventArgs> IsKeyboardFocusedChanged
            {
                get => new(element, "keyfocused", handler =>
                {
                    void On(object? s, AvaloniaPropertyChangedEventArgs e) { if (e.Property == InputElement.IsFocusedProperty) handler(s!, EventArgs.Empty); }
                    element.PropertyChanged += On; return () => element.PropertyChanged -= On;
                });
                set { }
            }
            public EventHook<System.Windows.Input.MouseButtonEventArgs> PreviewMouseRightButtonUp
            {
                get => new(element, "prup", handler =>
                {
                    // A menu the press opened has the mouse in WPF, so the release is the menu's and not the page's.
                    void On(object? s, PointerReleasedEventArgs e) { if (e.InitialPressMouseButton == Avalonia.Input.MouseButton.Right && ContextMenu.OpenNow.Count == 0) handler(s!, new(e, System.Windows.Input.MouseButton.Right, 1)); }
                    element.AddHandler(InputElement.PointerReleasedEvent, On, RoutingStrategies.Tunnel); return () => element.RemoveHandler(InputElement.PointerReleasedEvent, On);
                });
                set { }
            }
        }
        extension(Avalonia.Controls.Shapes.Shape shape)
        {
            // Avalonia has one cap for both ends and no triangle; a tapered end draws flat.
            public PenLineCap StrokeStartLineCap { get => Cap(shape); set => SetCap(shape, value); }
            public PenLineCap StrokeEndLineCap { get => Cap(shape); set => SetCap(shape, value); }
            public PenLineJoin StrokeLineJoin { get => shape.StrokeJoin; set => shape.StrokeJoin = value; }
        }
        private static PenLineCap Cap(Avalonia.Controls.Shapes.Shape shape) => shape.StrokeLineCap switch { Avalonia.Media.PenLineCap.Round => PenLineCap.Round, Avalonia.Media.PenLineCap.Square => PenLineCap.Square, _ => PenLineCap.Flat };
        private static void SetCap(Avalonia.Controls.Shapes.Shape shape, PenLineCap cap) => shape.StrokeLineCap = cap switch { PenLineCap.Round => Avalonia.Media.PenLineCap.Round, PenLineCap.Square => Avalonia.Media.PenLineCap.Square, _ => Avalonia.Media.PenLineCap.Flat };

        extension(ScrollChangedEventArgs e)
        {
            public double HorizontalChange => e.OffsetDelta.X;
            public double VerticalChange => e.OffsetDelta.Y;
            public double ExtentWidthChange => e.ExtentDelta.X;
            public double ExtentHeightChange => e.ExtentDelta.Y;
            public double ViewportWidthChange => e.ViewportDelta.X;
            public double ViewportHeightChange => e.ViewportDelta.Y;
        }
        extension(KeyModifiers) { public static KeyModifiers Windows => KeyModifiers.Meta; }
        extension(Rect rect)
        {
            public Point Location => rect.Position;
            public Rect WithLocation(Point at) => new(at, rect.Size);
        }
        extension(FontFamily family)
        {
            private Avalonia.Media.FontMetrics? Metrics => FontManager.Current.TryGetGlyphTypeface(new Avalonia.Media.Typeface(family), out var face) ? face.Metrics : null;
            /// <summary>As a share of the font size, WPF's unit. The fallback is Segoe UI's own.</summary>
            public double Baseline => family.Metrics is { } m ? Math.Abs(m.Ascent) / (double)m.DesignEmHeight : 1.079;
            public double LineSpacing => family.Metrics is { } m ? (Math.Abs(m.Ascent) + Math.Abs(m.Descent) + m.LineGap) / (double)m.DesignEmHeight : 1.33;
        }
        extension(BlurEffect effect)
        {
            public KernelType KernelType { get => KernelType.Gaussian; set { } }
            public RenderingBias RenderingBias { get => RenderingBias.Quality; set { } }
        }
        extension(Geometry geometry)
        {
            public PathGeometry GetFlattenedPathGeometry() => Outlines.Flatten(geometry);
        }
        extension(TextBlock) { public static AvaloniaProperty TextEffectsProperty => TextEffectCollection.Property; }
        extension(ItemsControl items)
        {
            public string DisplayMemberPath { get => ""; set => items.DisplayMemberBinding = new Avalonia.Data.ReflectionBinding(value); }
            public Avalonia.Styling.IStyle? ItemContainerStyle { get => items.ItemContainerTheme; set => items.ItemContainerTheme = (Avalonia.Styling.ControlTheme?)value; }
        }
        extension(SelectingItemsControl items) { public string SelectedValuePath { get => ""; set => items.SelectedValueBinding = new Avalonia.Data.ReflectionBinding(value); } }
        public static void Add(this TextDecorationCollection to, TextDecorationCollection more) => to.AddRange(more);
        public static DropShadowEffect CloneCurrentValue(this DropShadowEffect from) => new() { BlurRadius = from.BlurRadius, Color = from.Color, Direction = from.Direction, Opacity = from.Opacity, ShadowDepth = from.ShadowDepth };
    }
}
