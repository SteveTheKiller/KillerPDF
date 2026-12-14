// The outlines WPF works out and this toolkit keeps to itself: a stroke's edge, and shapes cut out of one another, as straight lines.
using SkiaSharp;

namespace KillerFamily.Compat;

internal static class Outlines
{
    private const int Steps = 12;   // straight lines to a curve

    /// <summary>The edge of <paramref name="path"/> drawn with <paramref name="pen"/>.</summary>
    internal static PathGeometry Widen(PathGeometry path, Avalonia.Media.IPen pen)
    {
        using var line = Skia(path);
        using var paint = new SKPaint
        {
            IsStroke = true, StrokeWidth = (float)pen.Thickness,
            StrokeCap = pen.LineCap switch { Avalonia.Media.PenLineCap.Round => SKStrokeCap.Round, Avalonia.Media.PenLineCap.Square => SKStrokeCap.Square, _ => SKStrokeCap.Butt },
            StrokeJoin = pen.LineJoin switch { Avalonia.Media.PenLineJoin.Round => SKStrokeJoin.Round, Avalonia.Media.PenLineJoin.Bevel => SKStrokeJoin.Bevel, _ => SKStrokeJoin.Miter },
        };
        using var edge = new SKPath();
        paint.GetFillPath(line, edge);
        return Straight(edge);
    }

    /// <summary>A shape as closed figures of straight lines, whose holes run the other way around.</summary>
    internal static PathGeometry Flatten(Geometry shape) { using var path = Skia(shape); return Straight(path); }

    private static SKPath Skia(Geometry? shape)
    {
        var path = new SKPath();
        switch (shape)
        {
            case RectangleGeometry: path.AddRect(Box(shape)); break;
            case EllipseGeometry: path.AddOval(Box(shape)); break;
            case GeometryGroup group:
                foreach (var child in group.Children) { using var part = Skia(child); Combine(ref path, part, SKPathOp.Union); }
                break;
            case CombinedGeometry both:
                path.Dispose();
                path = Skia(both.Geometry1);
                using (var second = Skia(both.Geometry2))
                    Combine(ref path, second, both.GeometryCombineMode switch
                    {
                        GeometryCombineMode.Exclude => SKPathOp.Difference, GeometryCombineMode.Intersect => SKPathOp.Intersect,
                        GeometryCombineMode.Xor => SKPathOp.Xor, _ => SKPathOp.Union,
                    });
                break;
            case PathGeometry drawn:
                foreach (var figure in drawn.Figures)
                {
                    path.MoveTo(At(figure.StartPoint));
                    foreach (var segment in figure.Segments)
                        if (segment is LineSegment line) path.LineTo(At(line.To));
                        else if (segment is PolyLineSegment lines) foreach (var point in lines.Points) path.LineTo(At(point));
                        else throw new NotSupportedException("A curve has no straight outline here.");
                    if (figure.IsClosed) path.Close();
                }
                break;
            case null: break;
            default: throw new NotSupportedException($"{shape.GetType().Name} has no straight outline here.");
        }
        return path;

        static SKPoint At(Point point) => new((float)point.X, (float)point.Y);
        static SKRect Box(Geometry shape) => new((float)shape.Bounds.Left, (float)shape.Bounds.Top, (float)shape.Bounds.Right, (float)shape.Bounds.Bottom);
        static void Combine(ref SKPath path, SKPath other, SKPathOp how)
        {
            var result = path.Op(other, how) ?? throw new InvalidOperationException("The shapes could not be combined.");
            path.Dispose();
            path = result;
        }
    }

    private static PathGeometry Straight(SKPath source)
    {
        // The figures are filled by their direction, so a hole has to run against what it is in.
        using var simple = source.Simplify() ?? new SKPath(source);
        using var wound = simple.ToWinding() ?? new SKPath(simple);
        var result = new PathGeometry { FillRule = Avalonia.Media.FillRule.NonZero };
        var points = new List<Point>();
        var corner = new SKPoint[4];
        using var walk = wound.CreateRawIterator();
        for (SKPathVerb verb; (verb = walk.Next(corner)) != SKPathVerb.Done;)
            switch (verb)
            {
                case SKPathVerb.Move: End(); Add(corner[0]); break;
                case SKPathVerb.Line: Add(corner[1]); break;
                case SKPathVerb.Quad: Curve(t => Mix(Mix(corner[0], corner[1], t), Mix(corner[1], corner[2], t), t)); break;
                case SKPathVerb.Conic:
                    float weight = walk.ConicWeight();
                    Curve(t =>
                    {
                        float a = (1 - t) * (1 - t), b = 2 * t * (1 - t) * weight, c = t * t, all = a + b + c;
                        return new((a * corner[0].X + b * corner[1].X + c * corner[2].X) / all, (a * corner[0].Y + b * corner[1].Y + c * corner[2].Y) / all);
                    });
                    break;
                case SKPathVerb.Cubic:
                    Curve(t =>
                    {
                        SKPoint middle = Mix(corner[1], corner[2], t);
                        return Mix(Mix(Mix(corner[0], corner[1], t), middle, t), Mix(middle, Mix(corner[2], corner[3], t), t), t);
                    });
                    break;
                case SKPathVerb.Close: End(); break;
            }
        End();
        return result;

        void Add(SKPoint point) => points.Add(new(point.X, point.Y));
        void Curve(Func<float, SKPoint> at) { for (int i = 1; i <= Steps; i++) Add(at(i / (float)Steps)); }
        void End()
        {
            if (points.Count > 2) result.Figures.Add(new PathFigure(points[0], [new PolyLineSegment(points.Skip(1).ToList(), true)], closed: true));
            points.Clear();
        }
        static SKPoint Mix(SKPoint a, SKPoint b, float t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
    }
}
