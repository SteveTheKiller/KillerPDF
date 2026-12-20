#if NET48 || WINDOWS
using System.Windows;
using System.Windows.Media;
#endif

namespace KillerPDF.Services
{
    /// <summary>Gradients in 0 to 1 coordinates, which the two UI toolkits state with different types.</summary>
    internal static class GradientPoint
    {
#if NET48 || WINDOWS
        internal static Point At(double x, double y) => new(x, y);
        /// <summary>A point in the brush's own units, for BrushMappingMode.Absolute.</summary>
        internal static Point Px(double x, double y) => new(x, y);
        /// <summary>Where a gradient runs in 0 to 1 coordinates; false for one stated any other way.</summary>
        internal static bool Ends(LinearGradientBrush brush, out Point start, out Point end)
        {
            (start, end) = (brush.StartPoint, brush.EndPoint);
            return brush.MappingMode == BrushMappingMode.RelativeToBoundingBox && brush.RelativeTransform.Value.IsIdentity && brush.Transform.Value.IsIdentity;
        }
        internal static LinearGradientBrush Down(Color top, Color bottom) => new(top, bottom, 90);
        /// <summary>WPF stretches the mask over whatever is drawn under it, so the area goes unused here.</summary>
        internal static void PushOpacityMask(this DrawingContext dc, Brush mask, Rect area) => dc.PushOpacityMask(mask);
#else
        internal static RelativePoint At(double x, double y) => new(x, y, RelativeUnit.Relative);
        internal static RelativePoint Px(double x, double y) => new(x, y, RelativeUnit.Absolute);
        internal static bool Ends(LinearGradientBrush brush, out Point start, out Point end)
        {
            (start, end) = (brush.StartPoint.Point, brush.EndPoint.Point);
            return brush.StartPoint.Unit == RelativeUnit.Relative && brush.EndPoint.Unit == RelativeUnit.Relative && brush.Transform == null;
        }
        internal static LinearGradientBrush Down(Color top, Color bottom) => new()
        {
            StartPoint = At(0, 0), EndPoint = At(0, 1), GradientStops = { new(top, 0), new(bottom, 1) },
        };
#endif
    }
}
