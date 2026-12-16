using System.Globalization;
using Avalonia.Controls;
using Avalonia.Layout;
using A = Avalonia;
using M = Avalonia.Media;

// Controls/LanguageFlags.cs draws the round flags with the Windows app's drawing types. These are the ones
// it needs beyond those in InkCanvas.cs, so that there is one copy of the flags.

namespace KillerPDF.Screens
{
    /// <summary>The round flag of a language, the same one the Windows app has in its menu.</summary>
    internal sealed class Flag : Control
    {
        private readonly System.Windows.Media.DrawingGroup _picture;
        private readonly M.IPen _rim;

        internal Flag(Kit kit, string language, double size)
        {
            var badge = (System.Windows.Controls.Grid)KillerPDF.Controls.LanguageFlags.Badge(Enum.Parse<Services.Locale>(language), size);
            _picture = badge.Children.OfType<System.Windows.Controls.Image>().Single().Source!.Picture;
            _rim = new M.Pen(kit.Veil(0.25));
            (Width, Height, VerticalAlignment) = (size, size, VerticalAlignment.Center);
            FlowDirection = M.FlowDirection.LeftToRight;   // a flag has the same sides in every language
        }

        internal bool HasPicture => _picture.Children.Count > 0;

        public override void Render(M.DrawingContext to)
        {
            var all = new A.Rect(Bounds.Size);
            using (to.PushGeometryClip(new M.EllipseGeometry(all)))
            using (to.PushTransform(A.Matrix.CreateScale(all.Width / 24, all.Height / 24)))
                foreach (var (fill, line, shape) in _picture.Children) to.DrawGeometry(fill?.Here, line?.Here, shape.Here);
            to.DrawEllipse(null, _rim, all.Deflate(0.5));
        }
    }
}

namespace KillerPDF.Services
{
    /// <summary>The languages under their names in the Windows app, as in <see cref="Screens.Words.Languages"/>.</summary>
    internal enum Locale { EnUS, Bn, CsCZ, De, Es, Fr, HuHU, ItIT, JaJP, KkKZ, PlPL, RuRU, NbNO, PtBR, TrTR, UkUA, ViVN, ZhCN, ZhTW, SlSI, SvSE, KoKR, Ar, HeIL, FaIR, UrPK, HiIN, IdID }
}

namespace System.Windows
{
    internal enum VerticalAlignment { Center }
    internal enum FlowDirection { RightToLeft }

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

    internal static class ColorConverter
    {
        public static object ConvertFromString(string text) { var c = M.Color.Parse(text); return Color.FromArgb(c.A, c.R, c.G, c.B); }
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
