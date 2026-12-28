using System.Globalization;
using Avalonia.Media.Imaging;
using A = Avalonia;
using M = Avalonia.Media;

// Controls/LanguageFlags.cs draws the round flags and Controls/GrainTexture.cs makes the film grain with the
// Windows app's types. These are the ones they need beyond those in InkCanvas.cs, so that there is one copy of
// both. Of the grain only the making of the tile is used here: handing it to the Windows app's brushes and
// theme files goes nowhere.

namespace KillerPDF.Services
{
    /// <summary>The languages under their names in the Windows app, as in <see cref="Screens.Words.Languages"/>.</summary>
    internal enum Locale { EnUS, Bn, CsCZ, De, Es, Fr, HuHU, ItIT, JaJP, KkKZ, PlPL, RuRU, NbNO, PtBR, TrTR, UkUA, ViVN, ZhCN, ZhTW, SlSI, SvSE, KoKR, Ar, HeIL, FaIR, UrPK, HiIN, IdID }

    internal static class ThemeManager
    {
        internal static event Action ThemeChanged { add { } remove { } }
    }
}

namespace System.Windows
{
    internal enum VerticalAlignment { Center }
    internal enum FlowDirection { RightToLeft }

    internal record struct Int32Rect(int X, int Y, int Width, int Height);

    internal class FrameworkElement
    {
        public double Width { get; set; }
        public double Height { get; set; }
        public double Opacity { get; set; }
        public bool IsHitTestVisible { get; set; }
        public VerticalAlignment VerticalAlignment { get; set; }
        public void SetResourceReference(object property, string name) { }
        public object? FindName(string name) => null;
    }

    /// <summary>The Windows app looks up its texts and colors here. These screens have Words and Palette.</summary>
    internal sealed class Application
    {
        internal static Application? Current => null;
        internal Dictionary<string, object> Resources { get; } = [];
        internal object? TryFindResource(string name) => Resources.GetValueOrDefault(name);
    }

    internal sealed class ResourceDictionary : Dictionary<string, object?>
    {
        internal bool Contains(string key) => ContainsKey(key);
    }
}

namespace System.Windows.Data
{
    internal enum BindingMode { OneWay }

    internal sealed record Binding(string Path)
    {
        public object? Source { get; set; }
        public BindingMode Mode { get; set; }
    }

    internal static class BindingOperations
    {
        internal static bool IsDataBound(object target, object property) => false;
        internal static void SetBinding(object target, object property, Binding binding) { }
    }
}

namespace System.Windows.Controls
{
    internal sealed class Grid : FrameworkElement
    {
        public List<FrameworkElement> Children { get; } = [];
    }

    internal sealed class Image : FrameworkElement
    {
        public Media.DrawingImage? Source { get; set; }
        public Media.Stretch Stretch { get; set; }
        public Media.Geometry? Clip { get; set; }
    }
}

namespace System.Windows.Shapes
{
    internal abstract class Shape : FrameworkElement
    {
        internal static readonly object StrokeProperty = new();
        public double StrokeThickness { get; set; }
    }

    internal sealed class Ellipse : Shape;
}

namespace System.Windows.Media
{
    internal enum Stretch { Fill, None }
    internal enum TileMode { Tile }
    internal enum BrushMappingMode { Absolute }
    internal enum PixelFormats { Bgra32 }

    internal static class Colors
    {
        internal static Color Gray { get; } = Color.FromRgb(128, 128, 128);
        internal static Color White { get; } = Color.FromRgb(255, 255, 255);
    }

    internal static class ColorConverter
    {
        public static object ConvertFromString(string text) { var c = M.Color.Parse(text); return Color.FromArgb(c.A, c.R, c.G, c.B); }
    }

    internal sealed class ImageBrush(Imaging.BitmapSource? picture = null) : Brush
    {
        internal static readonly object ImageSourceProperty = new();
        public Imaging.BitmapSource? ImageSource { get; set; } = picture;
        public TileMode TileMode { get; set; }
        public BrushMappingMode ViewportUnits { get; set; }
        public Rect Viewport { get; set; }
        public Stretch Stretch { get; set; }
        internal override M.IImmutableBrush Here => throw new NotSupportedException();
    }

    internal sealed class DrawingImage(DrawingGroup picture)
    {
        internal DrawingGroup Picture => picture;
        public void Freeze() { }
    }

    internal sealed record GeometryDrawing(Brush? Fill, Pen? Line, Geometry Shape);

    internal sealed class DrawingCollection : List<GeometryDrawing>;

    internal sealed class EllipseGeometry(Point center, double x, double y) : Geometry
    {
        internal override M.Geometry Here => new M.EllipseGeometry(new A.Rect(center.X - x, center.Y - y, x * 2, y * 2));
    }

    internal sealed class TranslateTransform(double x, double y)
    {
        internal A.Matrix Here => A.Matrix.CreateTranslation(x, y);
    }

    /// <summary>A shape that Avalonia has made already, and that can be moved.</summary>
    internal sealed class MadeGeometry(M.Geometry? shape) : Geometry
    {
        public override Rect Bounds => shape is null ? default : new(shape.Bounds.X, shape.Bounds.Y, shape.Bounds.Width, shape.Bounds.Height);
        internal override M.Geometry Here
        {
            get
            {
                if (shape != null && Transform != null) shape.Transform = new M.MatrixTransform(Transform.Here);
                return shape ?? new M.StreamGeometry();
            }
        }
    }

    internal sealed record Typeface(string Name);

    internal sealed class FormattedText(string text, CultureInfo culture, double size, Brush brush)
    {
        // The font is the app's own, with the phone's behind it. Segoe UI is only on Windows.
        public FormattedText(string text, CultureInfo culture, FlowDirection _, Typeface _1, double size, Brush brush, double _2) : this(text, culture, size, brush) { }

        public Geometry BuildGeometry(Point at) => new MadeGeometry(
            new M.FormattedText(text, culture, M.FlowDirection.RightToLeft, new M.Typeface(KillerPDF.Screens.Kit.Sans), size, brush.Here).BuildGeometry(at.Here));
    }
}

namespace System.Windows.Media.Imaging
{
    internal abstract class BitmapSource
    {
        internal abstract Bitmap Picture { get; }
        public void Freeze() { }
    }

    internal sealed class WriteableBitmap(int width, int height, double dpiX, double dpiY, PixelFormats format, object? palette) : BitmapSource
    {
        private readonly A.Media.Imaging.WriteableBitmap _picture = new(new A.PixelSize(width, height), new A.Vector(dpiX, dpiY), A.Platform.PixelFormat.Bgra8888, A.Platform.AlphaFormat.Unpremul);
        internal override Bitmap Picture => _picture;

        public void WritePixels(Int32Rect area, byte[] pixels, int stride, int offset)
        {
            _ = (format, palette);
            using var to = _picture.Lock();
            for (int y = 0; y < area.Height; y++) Runtime.InteropServices.Marshal.Copy(pixels, offset + y * stride, to.Address + y * to.RowBytes, area.Width * 4);
        }
    }
}
