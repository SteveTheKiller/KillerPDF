using Avalonia.Media.Immutable;
using A = Avalonia;
using M = Avalonia.Media;

// Controls/TrashPolkaInk.cs draws the Trash Polka ink with the Windows app's drawing types. These are
// the few of them it uses, under their own names and drawing with Avalonia, so that the same file draws
// the same picture here and there is one copy of it. WpfTypes.cs has the rest, for the flags and the grain.

namespace KillerPDF.Services
{
    /// <summary>Services/GradientPoint.cs for the drawing types below, whose gradients always run in 0 to 1.</summary>
    internal static class GradientPoint
    {
        internal static System.Windows.Point At(double x, double y) => new(x, y);
    }
}

namespace System.Windows
{
    internal record struct Point(double X, double Y)
    {
        public static Point operator +(Point p, Vector v) => new(p.X + v.X, p.Y + v.Y);
        public static Point operator -(Point p, Vector v) => new(p.X - v.X, p.Y - v.Y);
        public static Vector operator -(Point a, Point b) => new(a.X - b.X, a.Y - b.Y);
        internal readonly A.Point Here => new(X, Y);
    }

    internal record struct Vector(double X, double Y)
    {
        public readonly double Length => Math.Sqrt(X * X + Y * Y);
        public static Vector operator *(Vector v, double by) => new(v.X * by, v.Y * by);
        public static Vector operator /(Vector v, double by) => new(v.X / by, v.Y / by);
        public static Vector operator +(Vector a, Vector b) => new(a.X + b.X, a.Y + b.Y);
    }

    internal record struct Size(double Width, double Height);

    internal record struct Rect(double X, double Y, double Width, double Height)
    {
        public readonly double Left => X;
        public readonly double Top => Y;
        public readonly double Right => X + Width;
        public readonly double Bottom => Y + Height;
        public readonly bool IsEmpty => Width <= 0 || Height <= 0;
        internal readonly A.Rect Here => new(X, Y, Width, Height);
    }
}

namespace System.Windows.Media
{
    // Public because Controls/SpokenColor.cs is, in the apps that say a color's name.
    public readonly record struct Color(byte A, byte R, byte G, byte B)
    {
        public static Color FromArgb(byte a, byte r, byte g, byte b) => new(a, r, g, b);
        public static Color FromRgb(byte r, byte g, byte b) => new(255, r, g, b);
        internal M.Color Here => new(A, R, G, B);
    }

    internal abstract class Brush
    {
        public void Freeze() { }
        internal abstract M.IImmutableBrush Here { get; }
    }

    internal sealed class SolidColorBrush(Color color) : Brush
    {
        public Color Color { get; set; } = color;
        public double Opacity => 1;
        internal override M.IImmutableBrush Here => new ImmutableSolidColorBrush(Color.Here);
    }

    internal static class Brushes
    {
        internal static Brush Transparent { get; } = new SolidColorBrush(default);
        internal static Brush White { get; } = new SolidColorBrush(Color.FromRgb(255, 255, 255));
    }

    internal sealed record GradientStop(Color Color, double Offset);

    internal sealed class LinearGradientBrush : Brush
    {
        public Point StartPoint { get; set; }
        public Point EndPoint { get; set; }
        public List<GradientStop> GradientStops { get; } = [];
        internal override M.IImmutableBrush Here => new ImmutableLinearGradientBrush(
            [.. GradientStops.Select(s => new ImmutableGradientStop(s.Offset, s.Color.Here))],
            startPoint: new(StartPoint.Here, A.RelativeUnit.Relative), endPoint: new(EndPoint.Here, A.RelativeUnit.Relative));
    }

    internal enum PenLineCap { Flat, Round, Triangle }
    internal enum PenLineJoin { Miter }
    internal enum SweepDirection { Clockwise }

    internal sealed class Pen(Brush brush, double thickness)
    {
        public PenLineCap StartLineCap { get; set; }
        public PenLineCap EndLineCap { get; set; }
        public PenLineJoin LineJoin { get; set; }
        internal double Thickness => thickness;
        // One cap is for both ends here, and none is a triangle. On lines a few pixels wide it does not show.
        internal M.IPen Here => new ImmutablePen(brush.Here, thickness, null, StartLineCap == PenLineCap.Round ? M.PenLineCap.Round : M.PenLineCap.Flat, M.PenLineJoin.Miter);
    }

    internal abstract class Geometry
    {
        public void Freeze() { }
        internal abstract M.Geometry Here { get; }
        public virtual Rect Bounds => new(Here.Bounds.X, Here.Bounds.Y, Here.Bounds.Width, Here.Bounds.Height);
        public TranslateTransform? Transform { get; set; }
        public static Geometry Parse(string path) => new MadeGeometry(M.Geometry.Parse(path));
    }

    internal sealed class RectangleGeometry(Rect area) : Geometry
    {
        internal Rect Area => area;
        internal override M.Geometry Here => new M.RectangleGeometry(area.Here);
    }

    internal sealed class StreamGeometry : Geometry
    {
        private readonly M.StreamGeometry _shape = new();
        internal override M.Geometry Here => _shape;
        public StreamGeometryContext Open() => new(_shape.Open());
    }

    internal sealed class StreamGeometryContext(M.StreamGeometryContext to) : IDisposable
    {
        private bool _open, _closed;

        public void BeginFigure(Point start, bool isFilled, bool isClosed)
        {
            End();
            to.BeginFigure(start.Here, isFilled);
            (_open, _closed) = (true, isClosed);
        }

        public void LineTo(Point point, bool isStroked, bool isSmoothJoin) => to.LineTo(point.Here, isStroked);

        private void End()
        {
            if (_open) to.EndFigure(_closed);
            _open = false;
        }

        public void Dispose() { End(); to.Dispose(); }
    }

    internal sealed record ArcSegment(Point Point, Size Size, double RotationAngle, bool IsLargeArc, SweepDirection SweepDirection, bool IsStroked);
    internal sealed record PathFigure(Point Start, IReadOnlyList<ArcSegment> Segments, bool Closed);

    internal sealed class PathGeometry(IReadOnlyList<PathFigure> figures) : Geometry
    {
        internal override M.Geometry Here
        {
            get
            {
                var shape = new M.StreamGeometry();
                using var to = shape.Open();
                foreach (var figure in figures)
                {
                    to.BeginFigure(figure.Start.Here, false);
                    foreach (var arc in figure.Segments)
                        to.ArcTo(arc.Point.Here, new(arc.Size.Width, arc.Size.Height), arc.RotationAngle, arc.IsLargeArc, M.SweepDirection.Clockwise, arc.IsStroked);
                    to.EndFigure(figure.Closed);
                }
                return shape;
            }
        }
    }

    internal sealed class RotateTransform(double angle, double centerX, double centerY)
    {
        internal A.Matrix Here => A.Matrix.CreateTranslation(-centerX, -centerY) * A.Matrix.CreateRotation(angle * Math.PI / 180) * A.Matrix.CreateTranslation(centerX, centerY);
    }

    /// <summary>A picture that is kept as the steps to draw it.</summary>
    internal sealed class DrawingGroup
    {
        private readonly List<Action<M.DrawingContext>> _steps = [];
        /// <summary>The flags are lists of shapes instead.</summary>
        public DrawingCollection Children { get; } = [];
        public Geometry? ClipGeometry { get; set; }
        public DrawingContext Open() => new(_steps);
        public void Freeze() { }
        internal void Draw(M.DrawingContext to) { foreach (var step in _steps) step(to); }
    }

    internal sealed class DrawingContext(List<Action<M.DrawingContext>> steps) : IDisposable
    {
        // What was pushed last and still has to be popped: its effect, its steps, and the area they cover.
        private sealed class Layer(Func<M.DrawingContext, A.Rect, IDisposable> begin)
        {
            internal readonly Func<M.DrawingContext, A.Rect, IDisposable> Begin = begin;
            internal readonly List<Action<M.DrawingContext>> Steps = [];
            internal A.Rect Covers;
        }

        private readonly Stack<Layer> _layers = [];

        private void Add(Action<M.DrawingContext> step, A.Rect covers = default)
        {
            if (!_layers.TryPeek(out var layer)) { steps.Add(step); return; }
            layer.Steps.Add(step);
            layer.Covers = layer.Covers == default ? covers : layer.Covers.Union(covers);
        }

        public void PushClip(RectangleGeometry area) => _layers.Push(new((to, _) => to.PushClip(area.Area.Here)));
        public void PushOpacity(double opacity) => _layers.Push(new((to, _) => to.PushOpacity(opacity)));
        public void PushTransform(RotateTransform turn) => _layers.Push(new((to, _) => to.PushTransform(turn.Here)));
        public void PushOpacityMask(Brush mask, Rect area) => _layers.Push(new((to, covers) => to.PushOpacityMask(mask.Here, covers == default ? area.Here : covers)));

        public void Pop()
        {
            var layer = _layers.Pop();
            Add(to => { using (layer.Begin(to, layer.Covers)) foreach (var step in layer.Steps) step(to); });
        }

        public void DrawRectangle(Brush? fill, Pen? line, Rect area) => Add(to => to.DrawRectangle(fill?.Here, line?.Here, area.Here), area.Here);
        public void DrawEllipse(Brush? fill, Pen? line, Point center, double x, double y) => Add(to => to.DrawEllipse(fill?.Here, line?.Here, center.Here, x, y));
        public void DrawGeometry(Brush? fill, Pen? line, Geometry shape) => Add(to => to.DrawGeometry(fill?.Here, line?.Here, shape.Here));
        public void DrawLine(Pen pen, Point from, Point end) =>
            Add(to => to.DrawLine(pen.Here, from.Here, end.Here), new A.Rect(from.Here, end.Here).Normalize().Inflate(pen.Thickness / 2));

        public void Dispose() { while (_layers.Count > 0) Pop(); }
    }
}
