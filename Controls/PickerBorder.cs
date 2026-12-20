using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
#if NET48 || WINDOWS
using BorderBase = System.Windows.Controls.Border;
#else
using BorderBase = KillerFamily.Compat.DrawnBorder;   // Avalonia seals its own Border's drawing
#endif

namespace KillerPDF.Controls
{
    // Clip content to the inner stroke edge without clipping the border's own paint.
    //
    // Under an app-size zoom the border also draws its own edges on whole device rows. The zoom is a
    // scale transform above the border, and layout rounding stops at it, so a 1 unit stroke at 150%
    // ran from row 140 to 141.5. The tabs that stand on a pane snap their feet to row 142, while the
    // stroke filled only row 140, which left the pane's line one row above the tab feet. Every edge
    // now rounds to the nearest device row, a half row rounding down the page, as the tab feet do.
    // Under Windows scaling alone layout rounding already does this, so Border draws as it always has.
    public sealed class PickerBorder : BorderBase
    {
        private UIElement? _clippedChild;
        private Geometry? _originalClip;
        private Geometry? _appliedClip;
        private Matrix? _renderedAt;

        /// <summary>
        /// A rect in a border's units moved so each edge lands on the nearest whole device row and column, a half
        /// rounding down and to the right. toDevice maps the border's units to device pixels.
        /// </summary>
        public static Rect SnapToRows(Rect local, Matrix toDevice)
        {
            Matrix back = toDevice;
            if (!back.HasInverse) return local;
            // WPF inverts in place; Avalonia returns the inverse, and a bare call there would do nothing.
#if NET48 || WINDOWS
            back.Invert();
#else
            back = back.Invert();
#endif
            static Point Snap(Point p) => new(Math.Floor(p.X + 0.5), Math.Floor(p.Y + 0.5));
            return new Rect(back.Transform(Snap(toDevice.Transform(local.TopLeft))),
                back.Transform(Snap(toDevice.Transform(local.BottomRight))));
        }

        /// <summary>
        /// The device rows a pane's edge line is drawn on, from its outer edge and its stroke in device pixels
        /// (negative for a bottom edge): Edge is the outer edge's row and Far the row past the stroke's inner edge,
        /// both rounded as SnapToRows rounds them.
        /// </summary>
        public static (double Edge, double Far) PaneLineRows(double outer, double inward)
            => (Math.Floor(outer + 0.5), Math.Floor(outer + inward + 0.5));

        /// <summary>This border's units to device pixels while an app-size zoom sits above it, else null.</summary>
        private Matrix? ZoomToDevice()
        {
            if (PresentationSource.FromVisual(this) is not { RootVisual: Visual root, CompositionTarget: { } target }
                || root == this || !this.IsDescendantOf(root) || this.TransformToAncestor(root) is not MatrixTransform zoom)
                return null;
            Matrix m = zoom.Matrix;
            if (m.M12 != 0 || m.M21 != 0 || (Math.Abs(m.M11) == 1 && Math.Abs(m.M22) == 1)) return null;
            // WPF's Append, written so Avalonia, whose Append returns its answer, gets it too.
            m = m * target.TransformToDevice;
            return m;
        }

        private Rect InnerRect(Size size)
        {
            Thickness t = BorderThickness;
            return new Rect(t.Left, t.Top, Math.Max(0, size.Width - t.Left - t.Right), Math.Max(0, size.Height - t.Top - t.Bottom));
        }

        protected override void OnRender(DrawingContext dc)
        {
            Matrix? zoom = ZoomToDevice();
            _renderedAt = zoom;
            if (zoom is not Matrix m)
            {
                base.OnRender(dc);
                return;
            }
            Thickness t = BorderThickness;
            CornerRadius r = CornerRadius;
            // Border's own radii: the corner radius runs down the middle of the stroke.
            static Size Out(double radius, double a, double b) => radius > 0 ? new Size(radius + a / 2, radius + b / 2) : new Size();
            static Size In(double radius, double a, double b) => new(Math.Max(0, radius - a / 2), Math.Max(0, radius - b / 2));
            Geometry outer = RoundedGeometry(SnapToRows(new Rect(RenderSize), m),
                Out(r.TopLeft, t.Left, t.Top), Out(r.TopRight, t.Right, t.Top),
                Out(r.BottomRight, t.Right, t.Bottom), Out(r.BottomLeft, t.Left, t.Bottom));
            bool edged = BorderBrush != null && (t.Left > 0 || t.Top > 0 || t.Right > 0 || t.Bottom > 0);
            if (!edged)
            {
                if (Background != null) dc.DrawGeometry(Background, null, outer);
                return;
            }
            Geometry inner = RoundedGeometry(SnapToRows(InnerRect(RenderSize), m),
                In(r.TopLeft, t.Left, t.Top), In(r.TopRight, t.Right, t.Top),
                In(r.BottomRight, t.Right, t.Bottom), In(r.BottomLeft, t.Left, t.Bottom));
            dc.DrawGeometry(BorderBrush, null, new CombinedGeometry(GeometryCombineMode.Exclude, outer, inner));
            if (Background != null) dc.DrawGeometry(Background, null, inner);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            Size result = base.ArrangeOverride(finalSize);
            // A new zoom or a move to a monitor with other scaling redraws the edges on that one's rows.
            Matrix? zoom = ZoomToDevice();
            if (zoom != _renderedAt) InvalidateVisual();
            UIElement? child = Child;
            if (_clippedChild != child)
            {
                if (_clippedChild != null && _clippedChild.Clip == _appliedClip)
                    _clippedChild.SetCurrentValue(ClipProperty, _originalClip);
                _clippedChild = child;
                _originalClip = child?.Clip;
            }
            if (child == null) return result;
            if (child.Clip != _appliedClip) _originalClip = child.Clip;

            // Snap the inset to whole device pixels at the scale this border really draws at. An
            // app-size zoom is a scale transform above the border, and it turns layout rounding
            // off, so a 1 unit stroke at 110% put the clip edge 1.1 pixels in: the part-covered row
            // let the border's own background show as a line where a tab joins the page.
            Thickness stroke = BorderThickness;
            DpiScale dpi = VisualTreeHelper.GetDpi(this);
            double scaleX = dpi.DpiScaleX, scaleY = dpi.DpiScaleY;
            if (PresentationSource.FromVisual(this)?.RootVisual is Visual root && root != this && this.IsDescendantOf(root)
                && this.TransformToAncestor(root) is MatrixTransform scaled)
            {
                scaleX *= Math.Abs(scaled.Matrix.M11);
                scaleY *= Math.Abs(scaled.Matrix.M22);
            }
            if (UseLayoutRounding || scaleX != dpi.DpiScaleX || scaleY != dpi.DpiScaleY)
            {
                stroke = new Thickness(Round(stroke.Left, scaleX), Round(stroke.Top, scaleY),
                    Round(stroke.Right, scaleX), Round(stroke.Bottom, scaleY));
            }
            Vector offset = VisualTreeHelper.GetOffset(child);
            var bounds = new Rect(stroke.Left - offset.X, stroke.Top - offset.Y,
                Math.Max(0, finalSize.Width - stroke.Left - stroke.Right),
                Math.Max(0, finalSize.Height - stroke.Top - stroke.Bottom));
            if (zoom is Matrix z)
            {
                // The clip follows the stroke's inner edge on the rows OnRender draws it on.
                Rect inner = SnapToRows(InnerRect(finalSize), z);
                bounds = new Rect(inner.X - offset.X, inner.Y - offset.Y, inner.Width, inner.Height);
            }
            CornerRadius radius = CornerRadius;
            Geometry clip = RoundedGeometry(bounds,
                new Size(Math.Max(0, radius.TopLeft - stroke.Left / 2), Math.Max(0, radius.TopLeft - stroke.Top / 2)),
                new Size(Math.Max(0, radius.TopRight - stroke.Right / 2), Math.Max(0, radius.TopRight - stroke.Top / 2)),
                new Size(Math.Max(0, radius.BottomRight - stroke.Right / 2), Math.Max(0, radius.BottomRight - stroke.Bottom / 2)),
                new Size(Math.Max(0, radius.BottomLeft - stroke.Left / 2), Math.Max(0, radius.BottomLeft - stroke.Bottom / 2)));
            if (_originalClip != null)
                clip = new CombinedGeometry(GeometryCombineMode.Intersect, _originalClip, clip);
            clip.Freeze();
            _appliedClip = clip;
            child.SetCurrentValue(ClipProperty, clip);
            return result;
        }

        private static double Round(double value, double scale) => Math.Round(value * scale) / scale;

        internal static StreamGeometry RoundedGeometry(Rect bounds, Size tl, Size tr, Size br, Size bl)
        {
            double x = bounds.X, y = bounds.Y, w = bounds.Width, h = bounds.Height;
            Fit(ref tl, ref tr, w, true);
            Fit(ref bl, ref br, w, true);
            Fit(ref tl, ref bl, h, false);
            Fit(ref tr, ref br, h, false);
            var geometry = new StreamGeometry();
            using (var context = geometry.Open())
            {
                context.BeginFigure(new Point(x + tl.Width, y), true, true);
                context.LineTo(new Point(x + w - tr.Width, y), true, false);
                Corner(context, new Point(x + w, y + tr.Height), tr);
                context.LineTo(new Point(x + w, y + h - br.Height), true, false);
                Corner(context, new Point(x + w - br.Width, y + h), br);
                context.LineTo(new Point(x + bl.Width, y + h), true, false);
                Corner(context, new Point(x, y + h - bl.Height), bl);
                context.LineTo(new Point(x, y + tl.Height), true, false);
                Corner(context, new Point(x + tl.Width, y), tl);
            }
            return geometry;
        }

        private static void Fit(ref Size first, ref Size second, double length, bool horizontal)
        {
            double a = horizontal ? first.Width : first.Height;
            double b = horizontal ? second.Width : second.Height;
            if (a + b <= length) return;
            double ratio = length / (a + b);
            if (horizontal) { first = new Size(a * ratio, first.Height); second = new Size(b * ratio, second.Height); }
            else { first = new Size(first.Width, a * ratio); second = new Size(second.Width, b * ratio); }
        }

        private static void Corner(StreamGeometryContext context, Point end, Size radius)
        {
            if (radius.Width == 0 || radius.Height == 0) context.LineTo(end, true, false);
            else context.ArcTo(end, radius, 0, false, SweepDirection.Clockwise, true, false);
        }
    }
}
