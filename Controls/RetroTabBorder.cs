using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace KillerPDF.Controls
{
    /// <summary>
    /// A document tab's face, drawn the way KillerShell's tabs are (its TabSurfaceBorder). The
    /// active tab draws its own outline and face; on 98SE with the strip below the page it also
    /// draws the tab's Win98 edges.
    /// </summary>
    /// <remarks>
    /// The template flips a bottom strip's tabs upside down, and flipping the top-strip bevels
    /// would flip Win98's light, which always comes from the top-left. So on a bottom strip the
    /// template's bevel borders are hidden and the edges are drawn here pixel by pixel: white left
    /// edge, #808080 then black on the right and along the foot, the shadow owning both foot
    /// corners, which are cut on the diagonal. No top edge: the tab hangs from the page.
    /// </remarks>
    public sealed class RetroTabBorder : Border, IOpenTab
    {
        public RetroTabBorder()
        {
            // The card's line can move without the tab being laid out again (the card's margin, the app size), so the
            // foot is measured after every layout pass while the tab is shown.
            Loaded += (_, _) => { LayoutUpdated -= OnLayoutUpdated; LayoutUpdated += OnLayoutUpdated; OnLayoutUpdated(null, EventArgs.Empty); };
            Unloaded += (_, _) => LayoutUpdated -= OnLayoutUpdated;
            PaneShade.Follow(this);
        }

        /// <summary>The open tab and its page are one piece, and the page's shadow (PaneShade) runs around both.</summary>
        TabFace? IOpenTab.Face
        {
            get
            {
                CornerRadius r = CornerRadius;
                double w = RenderSize.Width, h = RenderSize.Height, most = Math.Min(h / 2, w / 4);
                bool open = Flares(out _, out _) && Background != null && Background is not SolidColorBrush { Color.A: 0 };
                return !open || !(w > 0) || !(h > 0) ? null : new TabFace(new Point(0, h), new Point(w, h), new Point(0, 0), r.TopLeft, r.TopRight,
                    FlareLeft ? Math.Min(r.TopLeft, most) : 0, FlareRight ? Math.Min(r.TopRight, most) : 0);
            }
        }

        public static readonly DependencyProperty RetroBottomEdgesProperty = DependencyProperty.Register(
            nameof(RetroBottomEdges), typeof(bool), typeof(RetroTabBorder),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

        public bool RetroBottomEdges
        {
            get => GetValue(RetroBottomEdgesProperty) is true;
            set => SetValue(RetroBottomEdgesProperty, value);
        }

        /// <summary>The card's edge color, run up the active tab's sides beneath a fading outline.</summary>
        public static readonly DependencyProperty DividerBrushProperty = DependencyProperty.Register(
            nameof(DividerBrush), typeof(Brush), typeof(RetroTabBorder),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public Brush? DividerBrush
        {
            get => (Brush?)GetValue(DividerBrushProperty);
            set => SetValue(DividerBrushProperty, value);
        }

        /// <summary>
        /// Whether the foot curves out on the left. False for a tab standing on the card's left edge:
        /// there is no card top edge to curve into, the curve falls outside the strip and is clipped,
        /// and its face fill would cut 4px out of the side line. The side runs straight down instead.
        /// </summary>
        public static readonly DependencyProperty FlareLeftProperty = DependencyProperty.Register(
            nameof(FlareLeft), typeof(bool), typeof(RetroTabBorder),
            new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsArrange | FrameworkPropertyMetadataOptions.AffectsRender));

        public bool FlareLeft
        {
            get => GetValue(FlareLeftProperty) is not false;   // on unless it is turned off
            set => SetValue(FlareLeftProperty, value);
        }

        /// <summary>The same as <see cref="FlareLeft"/> for a tab standing on the card's right edge.</summary>
        public static readonly DependencyProperty FlareRightProperty = DependencyProperty.Register(
            nameof(FlareRight), typeof(bool), typeof(RetroTabBorder),
            new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsArrange | FrameworkPropertyMetadataOptions.AffectsRender));

        public bool FlareRight
        {
            get => GetValue(FlareRightProperty) is not false;
            set => SetValue(FlareRightProperty, value);
        }

        /// <summary>
        /// 98SE bottom strip: the selected tab stands on the page's left edge, so its left side is the
        /// page's own border (#808080 rule, white, #dfdfdf) carried straight down rather than a fresh
        /// white highlight that jogs the edge one column out.
        /// </summary>
        public static readonly DependencyProperty PageEdgeLeftProperty = DependencyProperty.Register(
            nameof(PageEdgeLeft), typeof(bool), typeof(RetroTabBorder),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

        public bool PageEdgeLeft
        {
            get => GetValue(PageEdgeLeftProperty) is true;
            set => SetValue(PageEdgeLeftProperty, value);
        }

        /// <summary>The open tab, which is one surface with the page under it.</summary>
        public static readonly DependencyProperty JoinsPageProperty = DependencyProperty.Register(
            nameof(JoinsPage), typeof(bool), typeof(RetroTabBorder),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

        public bool JoinsPage
        {
            get => GetValue(JoinsPageProperty) is true;
            set => SetValue(JoinsPageProperty, value);
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            _retro = Retro();
            if (_retro != null)
            {
                // 98SE off 100%: the face ends on the same whole pixels as the lines around it (RetroTabLines).
                Thickness b = BorderThickness;
                double w = RenderSize.Width, h = RenderSize.Height;
                if (Background != null && w > b.Right) drawingContext.DrawRectangle(Background, null, _retro.Place(new Rect(0, 0, w - b.Right, h)));
                // What the page's own two lines leave in their last row would show as a line under the open tab.
                if (JoinsPage && Background != null && _retro.OverPage(new Rect(0, 0, w - b.Right, h)) is { } page) drawingContext.DrawRectangle(Background, null, page);
                if (BorderBrush != null && b.Right > 0 && w > b.Right) drawingContext.DrawRectangle(BorderBrush, null, _retro.Place(new Rect(w - b.Right, 0, b.Right, h)));
            }
            else if (RetroBottomEdges || !DrawRoundedTop(drawingContext)) base.OnRender(drawingContext);
            if (RetroBottomEdges) DrawRetroBottomEdges(drawingContext);
        }

        // Where 98SE's lines go when a unit isn't a whole number of pixels. Null in the other themes and at 100%.
        private RetroGrid? _retro;
        private RetroGrid? Retro() => TryFindResource("RetroTabJoinVisibility") is Visibility.Visible ? RetroGrid.For(this, this, FootEdge) : null;

        /// <summary>
        /// The active tab: its outline rounds the top corners at CornerRadius and the face inside
        /// rounds them 1px less, so the face nests in the outline. A plain Border works the inner
        /// curve out from each side's thickness, which under the 3px top stripe flattened the
        /// face's corners almost square. False for any other tab, which Border draws as before.
        /// </summary>
        private bool DrawRoundedTop(DrawingContext dc)
        {
            CornerRadius r = CornerRadius;
            Thickness b = BorderThickness;
            if ((r.TopLeft <= 0 && r.TopRight <= 0) || r.BottomLeft > 0 || r.BottomRight > 0 || b.Top <= 0) return false;
            var outer = new Rect(RenderSize);
            if (outer.Width <= b.Left + b.Right || outer.Height <= b.Top + b.Bottom) return false;
            var inner = new Rect(b.Left, b.Top, outer.Width - b.Left - b.Right, outer.Height - b.Top - b.Bottom);
            Geometry outerShape = TopRounded(outer, r.TopLeft, r.TopRight);
            Geometry face = TopRounded(inner, Math.Max(0, r.TopLeft - 1), Math.Max(0, r.TopRight - 1));
            // On a single pane the outline's sides fade out toward the tab's foot, and the card's
            // own edge only starts below the tab, which left a gap between the two. The card's
            // edge runs on up the sides beneath the outline, so the accent fades into it.
            // A flaring side stops on the row its curve lands on: past it the side line showed as a stray dot beyond the
            // curve, in the extra row the card tucks under off 100%.
            // A flaring side ends on the row its curve starts on, and the curve carries the line on from there. Drawn
            // to the tab's last row and painted over below the curve, the side still showed off 100%, a straight line
            // running on down beside the curve (Steve 2026-11-27).
            // The width stays as it is: display scaling makes it a fraction, and rounded, the right foot stood beside its side.
            double fw = outer.Width, fh = Math.Round(outer.Height);
            bool curves = BorderBrush != null && b.Left > 0 && b.Right > 0;
            double leftStop = curves && FlareLeft && CurveStart(r.TopLeft, fw, fh) is double ls ? ls : outer.Height;
            double rightStop = curves && FlareRight && CurveStart(r.TopRight, fw, fh) is double rs ? rs : outer.Height;
            if (DividerBrush is Brush edge && BorderBrush is not SolidColorBrush)
            {
                if (b.Left > 0 && leftStop > r.TopLeft) dc.DrawRectangle(edge, null, new Rect(0, r.TopLeft, b.Left, leftStop - r.TopLeft));
                if (b.Right > 0 && rightStop > r.TopRight)
                    dc.DrawRectangle(edge, null, new Rect(outer.Width - b.Right, r.TopRight, b.Right, rightStop - r.TopRight));
            }
            if (BorderBrush != null)
            {
                Geometry outline = new CombinedGeometry(GeometryCombineMode.Exclude, outerShape, face);
                if (leftStop < outer.Height)
                    outline = new CombinedGeometry(GeometryCombineMode.Exclude, outline,
                        new RectangleGeometry(new Rect(-1, leftStop, b.Left + 1, outer.Height - leftStop + 1)));
                if (rightStop < outer.Height)
                    outline = new CombinedGeometry(GeometryCombineMode.Exclude, outline,
                        new RectangleGeometry(new Rect(outer.Width - b.Right, rightStop, b.Right + 1, outer.Height - rightStop + 1)));
                dc.DrawGeometry(BorderBrush, null, outline);
            }
            // The face and the side column under each curve (DrawFlare) meet inside a pixel off 100%. Each covered only its part of
            // that pixel, and the strip showed through as a thin line straight down through the foot. The page's color goes under it.
            if (Outside is Brush under)
            {
                if (leftStop < outer.Height) dc.DrawRectangle(under, null, new Rect(b.Left - 0.5, leftStop, 1.5, outer.Height - leftStop));
                if (rightStop < outer.Height)
                {
                    double from = outer.Width - b.Right - 1;
                    dc.DrawRectangle(under, null, new Rect(from, rightStop, Math.Max(outer.Width, fw) - 0.5 - from, outer.Height - rightStop));
                }
            }
            if (Background != null) dc.DrawGeometry(Background, null, face);
            DrawFlare(dc, outer, b);
            return true;
        }

        // The face inside a foot's curve lies outside the tab. A theme's painted face (Trash Polka's ink, ThemeMotif) is
        // clipped to the tab's own rectangle and paints nothing there, so the card's top line under the next tab
        // showed through and ran on to the tab's side (Steve 2026-11-26). Out there the face takes the pane's own
        // solid color: the active tab's face is ContentPaneBrush, the base the painted face is laid over.
        private Brush? Outside => Background is SolidColorBrush ? Background : TryFindResource("ContentPaneBrush") as SolidColorBrush ?? Background;

        /// <summary>
        /// The active tab's grain sits in the child and reaches past the padding to cover the
        /// whole face, so it kept square corners over the rounded face. Clipping the child to the
        /// face (in the child's own coordinates) rounds the grain with it; the title and close
        /// button sit inside the padding and are untouched. Where the foot flares, the clip also takes
        /// in the stretch beside the tab inside each curve, which the grain reaches out over (FaceBleed).
        /// </summary>
        protected override Size ArrangeOverride(Size arrangeSize)
        {
            Size arranged = base.ArrangeOverride(arrangeSize);
            if (Child is UIElement child)
            {
                CornerRadius r = CornerRadius;
                Thickness b = BorderThickness, p = Padding;
                bool rounded = !RetroBottomEdges && (r.TopLeft > 0 || r.TopRight > 0) &&
                               r.BottomLeft <= 0 && r.BottomRight <= 0 && b.Top > 0;
                double w = arranged.Width - b.Left - b.Right, h = arranged.Height - b.Top - b.Bottom;
                if (!(rounded && w > 0 && h > 0)) child.Clip = null;
                else
                {
                    Geometry face = TopRounded(new Rect(-p.Left, -p.Top, w, h), Math.Max(0, r.TopLeft - 1), Math.Max(0, r.TopRight - 1));
                    double fw = arranged.Width, fh = Math.Round(arranged.Height);
                    if (Flares(out _, out _))
                    {
                        var shape = new GeometryGroup { FillRule = FillRule.Nonzero };
                        shape.Children.Add(face);
                        var shift = new TranslateTransform(-b.Left - p.Left, -b.Top - p.Top);
                        foreach (FootParts? foot in new[]
                                 {
                                     FlareLeft ? FootShape(r.TopLeft, 0, -1, fw, fh) : null,
                                     FlareRight ? FootShape(r.TopRight, fw - 1, 1, fw, fh) : null,
                                 })
                            if (foot != null)
                            {
                                Geometry placed = foot.Outside.Clone();
                                placed.Transform = shift;
                                shape.Children.Add(placed);
                            }
                        shape.Freeze();
                        face = shape;
                    }
                    child.Clip = face;
                }
            }
            return arranged;
        }

        /// <summary>
        /// The tab's foot curves out into the card's top edge on both sides (#528), so the outline
        /// runs from the tab into the pane's border without a hard corner.
        /// </summary>
        /// <remarks>
        /// The foot is the top corner turned inside out (Steve 2026-11-27): the same radius and the same 1px stroke, drawn
        /// as the same kind of arc, so the bottom curve reads as the top one reversed. It was a four-row pixel staircase,
        /// which came out as a straight diagonal. The arc leaves the side column at the radius's height and lands on the
        /// card's border line (FootEdge), wherever the card tucks under the strip. Without FootEdge it lands on the tab's
        /// last row.
        /// </remarks>
        private void DrawFlare(DrawingContext dc, Rect outer, Thickness b)
        {
            double w = outer.Width, h = Math.Round(outer.Height);
            if (BorderBrush is not Brush border || b.Left <= 0 || b.Right <= 0) return;
            // A fading outline (an unfocused pane) is all but gone at the foot, where the card's own edge runs up the
            // side beneath it, so the curve carries that edge on. A solid ring carries itself.
            Brush edge = BorderBrush is SolidColorBrush ? border : DividerBrush ?? border;
            Brush? outside = Outside;
            if (FlareLeft && FootShape(CornerRadius.TopLeft, 0, -1, w, h) is { } left) Foot(left, _shadeLeft);
            if (FlareRight && FootShape(CornerRadius.TopRight, w - 1, 1, w, h) is { } right) Foot(right, _shadeRight);

            void Foot(FootParts f, Color shade)
            {
                // The face runs under the stroke, so the stroke's edge never shows the strip through a seam. Inside the
                // tab (the side column) it is the tab's own face; outside it is the pane color, under the grain that
                // reaches out over it from the child (FaceBleed).
                // The side column takes the face down to the tab's last row, over the outline's side, which is solid at
                // the foot and otherwise showed as a dot past the curve where the card tucks further under.
                // The pane color goes down first as one shape over the side column and beside it. Filled apart, the two met
                // mid-pixel off 100% and the strip showed through the seam: a dark line down the side below the curve's
                // start (Steve 2026-11-27). The tab's own face is then laid over the side column.
                Geometry faceArea = new CombinedGeometry(GeometryCombineMode.Exclude, f.Quarter, f.Hole);
                Geometry column = new CombinedGeometry(GeometryCombineMode.Exclude, f.Column, f.Hole);
                if (outside != null)
                    dc.DrawGeometry(outside, null, new GeometryGroup { FillRule = FillRule.Nonzero, Children =
                        { column, new CombinedGeometry(GeometryCombineMode.Intersect, faceArea, f.Beyond), f.Past } });
                if (Background != null) dc.DrawGeometry(Background, null, column);
                dc.DrawGeometry(edge, null, f.Stroke);
                // The strip's shadow (FootShade) lies over the card's line but under the tab, so the line it lands on
                // reads darker than the curve drawn here: a bright step where they met. The curve takes that shadow on
                // toward its foot, none where it leaves the side and the line's own at the landing.
                if (shade.A > 0)
                {
                    Rect span = f.Quarter.Bounds;
                    var fade = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute,
                        StartPoint = new Point(0, span.Top), EndPoint = new Point(0, Math.Max(span.Top, span.Bottom - Landing(h).Row)) };
                    fade.GradientStops.Add(new GradientStop(Color.FromArgb(0, shade.R, shade.G, shade.B), 0));
                    fade.GradientStops.Add(new GradientStop(shade, 1));
                    fade.Freeze();
                    dc.DrawGeometry(fade, null, f.Stroke);
                }
            }
        }

        /// <summary>One foot's curve: the stroke, the corner box it sits in, and the face beside the tab inside it.</summary>
        private sealed record FootParts(Geometry Quarter, Geometry Hole, Geometry Stroke, Geometry Column, Geometry Beyond, Geometry Past, Geometry Outside);

        /// <summary>
        /// The curve on one side. side: the side column's left x. dir: -1 curves left, 1 curves right. The curve lands
        /// on the card's edge line where FootEdge says it runs, or on the tab's last row without one.
        /// </summary>
        /// <summary>The row where a foot's curve leaves the side, or null when the foot draws no curve.</summary>
        private double? CurveStart(double radius, double w, double h)
        {
            double r = Math.Min(radius, Math.Min(h / 2, w / 4));
            return r < 2 ? null : Landing(h).Foot - r;
        }

        private FootParts? FootShape(double radius, double side, int dir, double w, double h)
        {
            // The stroke's outer edge takes the top corner's radius and its inner edge one less, the top's own pair,
            // with the face on the far side of the stroke from the arc's center. Where it lands, the stroke is as thick
            // as the card's line, so the two are one line.
            double r = Math.Min(radius, Math.Min(h / 2, w / 4));
            if (r < 2) return null;
            (double foot, double row) = Landing(h);
            double near = r - 1;
            // The center sits out from the side and up from the landing line, so the stroke is the side column where it
            // leaves and the card's line where it lands.
            var center = new Point(dir > 0 ? side + 1 + near : side - near, foot - r);
            var box = new Rect(Math.Min(side, center.X), center.Y, Math.Abs(center.X - side) + (dir > 0 ? 0 : 1), foot - center.Y);
            var quarter = new RectangleGeometry(box);
            var hole = new EllipseGeometry(center, near, Math.Max(0, r - row));
            Geometry stroke = new CombinedGeometry(GeometryCombineMode.Intersect, quarter,
                new CombinedGeometry(GeometryCombineMode.Exclude, new EllipseGeometry(center, r, r), hole));
            // The side column runs on to the tab's last row; beside the tab stops on the landing row.
            var column = new RectangleGeometry(new Rect(side, center.Y, 1, h - center.Y));
            var beyond = new RectangleGeometry(dir > 0
                ? new Rect(side + 1, center.Y, center.X - side - 1, foot - center.Y)
                : new Rect(center.X, center.Y, side - center.X, foot - center.Y));
            // Past the landing, where the card tucks under the strip, the tab's face runs on to its last row over the
            // card's line and the strip's shadow. Beside the tab it runs on the same way out to where the curve lands:
            // stopping at the tab's side left the shadow there as a dark stub sticking out of the line over the curve.
            var past = new RectangleGeometry(dir > 0
                ? new Rect(side + 1, foot, Math.Max(0, center.X - side - 1), Math.Max(0, h - foot))
                : new Rect(center.X, foot, Math.Max(0, side - center.X), Math.Max(0, h - foot)));
            // Past the stroke: the side column and the stretch beside the tab, which the child's grain covers.
            Geometry outsideStroke = new CombinedGeometry(GeometryCombineMode.Exclude,
                new GeometryGroup { FillRule = FillRule.Nonzero, Children = { beyond, column, past } }, new EllipseGeometry(center, r, r));
            return new FootParts(quarter, hole, stroke, column, beyond, past, outsideStroke);
        }

        public static readonly DependencyProperty FootEdgeProperty = DependencyProperty.Register(
            nameof(FootEdge), typeof(Border), typeof(RetroTabBorder),
            new FrameworkPropertyMetadata(null, (d, _) => ((RetroTabBorder)d).MeasureFoot()));
        /// <summary>
        /// The card whose edge line the foot's curves land on (PdfViewer.TabFootEdge). Where that line runs is measured,
        /// not worked out: off 100% the app size is a zoom with layout rounding off (AppScale), so the line sits a fraction
        /// of a device row from any whole unit. A curve placed in whole units landed half a row off it, a blocky ear one
        /// pixel above the line at each foot.
        /// </summary>
        public Border? FootEdge
        {
            get => (Border?)GetValue(FootEdgeProperty);
            set => SetValue(FootEdgeProperty, value);
        }

        public static readonly DependencyProperty FootShadeProperty = DependencyProperty.Register(
            nameof(FootShade), typeof(Border), typeof(RetroTabBorder),
            new FrameworkPropertyMetadata(null, (d, _) => ((RetroTabBorder)d).MeasureFoot()));
        /// <summary>
        /// The strip's shadow (PdfViewer.TabFootShade), painted over the card's line and under the tabs. Each foot's curve
        /// takes on what it lays over the line where the curve lands. Its Background and OpacityMask are read as solid or
        /// linear gradient brushes; anything else casts no shade on the curve.
        /// </summary>
        public Border? FootShade
        {
            get => (Border?)GetValue(FootShadeProperty);
            set => SetValue(FootShadeProperty, value);
        }

        // The card's line in the tab's own units: the far edge (where the curve lands) and its thickness. NaN when unmeasured.
        private double _footLine = double.NaN, _footRow = 1;
        // What FootShade lays over the line where each foot lands. Transparent for none.
        private Color _shadeLeft, _shadeRight;

        /// <summary>Where the curve lands: the measured line, or the tab's last row.</summary>
        private (double Foot, double Row) Landing(double h)
            => double.IsNaN(_footLine) ? (h, 1) : (_footLine, _footRow);

        private void OnLayoutUpdated(object? sender, EventArgs e)
        {
            MeasureFoot();
            RetroGrid? now = Retro();
            if (now == null ? _retro != null : !now.Same(_retro)) InvalidateVisual();
        }

        /// <summary>Finds the card's line in the tab's units, and re-lays the tab when it moved.</summary>
        private void MeasureFoot()
        {
            double line = double.NaN, row = 1;
            if (FootEdge is { } pane && Flares(out CornerRadius r, out _) && ActualHeight > 0 && pane.ActualHeight > 0
                && PresentationSource.FromVisual(this) is { RootVisual: { } root, CompositionTarget: { } target }
                && PresentationSource.FromVisual(pane) != null)
            {
                try
                {
                    double h = Math.Round(ActualHeight), ph = pane.ActualHeight;
                    // The tab stands on the side of the card its foot is nearer; the line is that side's border.
                    bool top = TransformToVisual(pane).Transform(new Point(0, h)).Y < ph / 2;
                    Thickness b = pane.BorderThickness;
                    double t = top ? b.Top : b.Bottom;
                    GeneralTransform toRoot = pane.TransformToAncestor(root);
                    GeneralTransform toTab = root.TransformToDescendant(this) ?? throw new InvalidOperationException();
                    // The card draws its line one whole device row per unit of thickness, from its outer edge rounded to
                    // the nearest device row: at 125% the edge at 61.25 draws on row 61 and the edge at 653.75 on row
                    // 653, never across two. The curve lands on that same band, in the tab's own units.
                    double dpi = target.TransformToDevice.M22;
                    if (!(dpi > 0)) throw new InvalidOperationException();
                    double outer = toRoot.Transform(new Point(0, top ? 0 : ph)).Y * dpi;
                    double inward = toRoot.Transform(new Point(0, top ? t : ph - t)).Y * dpi - outer;
                    double edge = Math.Floor(outer + 0.5), rows = Math.Max(1, Math.Round(Math.Abs(inward)));
                    double Local(double device) => toTab.Transform(new Point(0, device / dpi)).Y;
                    double a = Local(edge), z = Local(edge + Math.Sign(inward) * rows);
                    double far = Math.Max(a, z), near = Math.Min(a, z);
                    // Only a line at the foot counts: a card edge anywhere else (mid-move, a tab in another strip) leaves
                    // the curve on the tab's last row.
                    double radius = Math.Max(r.TopLeft, r.TopRight);
                    if (t > 0 && far - near > 0 && far > h - radius / 2 && far <= h + 4)
                    {
                        line = far;
                        row = far - near;
                    }
                }
                catch (InvalidOperationException)
                {
                    // Not in the same tree yet, or the tab is squashed flat mid-animation.
                }
            }
            Color shadeLeft = default, shadeRight = default;
            if (!double.IsNaN(line) && FootShade is { } shadow && Flares(out CornerRadius fr, out _))
            {
                double mid = line - row / 2, w = Math.Round(ActualWidth);
                shadeLeft = ShadeAt(shadow, new Point(-fr.TopLeft / 2, mid));
                shadeRight = ShadeAt(shadow, new Point(w + fr.TopRight / 2, mid));
            }
            bool same = double.IsNaN(line) ? double.IsNaN(_footLine)
                : !double.IsNaN(_footLine) && Math.Abs(line - _footLine) < 0.001 && Math.Abs(row - _footRow) < 0.001;
            if (same && shadeLeft == _shadeLeft && shadeRight == _shadeRight) return;
            bool moved = !same;
            _footLine = line;
            _footRow = row;
            _shadeLeft = shadeLeft;
            _shadeRight = shadeRight;
            if (moved) InvalidateArrange();
            InvalidateVisual();
        }

        /// <summary>What the shadow lays over the point (in the tab's units): its color, alpha included.</summary>
        private Color ShadeAt(Border shadow, Point local)
        {
            try
            {
                if (!shadow.IsVisible || !(shadow.ActualWidth > 0) || !(shadow.ActualHeight > 0)) return default;
                Point p = TransformToVisual(shadow).Transform(local);
                if (p.X < 0 || p.Y < 0 || p.X > shadow.ActualWidth || p.Y > shadow.ActualHeight) return default;
                var rel = new Point(p.X / shadow.ActualWidth, p.Y / shadow.ActualHeight);
                if (BrushAt(shadow.Background, rel) is not Color fill) return default;
                double mask = shadow.OpacityMask == null ? 1 : BrushAt(shadow.OpacityMask, rel) is Color m ? m.A / 255.0 : 0;
                double alpha = fill.A / 255.0 * mask * shadow.Opacity;
                return alpha <= 0 ? default : Color.FromArgb((byte)Math.Round(Math.Min(1, alpha) * 255), fill.R, fill.G, fill.B);
            }
            catch (InvalidOperationException)
            {
                return default; // Not in the same tree.
            }
        }

        /// <summary>A solid or bounding-box linear gradient brush's color at a point relative to the box, or null.</summary>
        private static Color? BrushAt(Brush? brush, Point rel)
        {
            Color c;
            if (brush is SolidColorBrush solid) c = solid.Color;
            else if (brush is LinearGradientBrush linear && linear.MappingMode == BrushMappingMode.RelativeToBoundingBox
                     && linear.GradientStops.Count > 0 && linear.RelativeTransform.Value.IsIdentity && linear.Transform.Value.IsIdentity)
            {
                Vector run = linear.EndPoint - linear.StartPoint;
                double t = run.LengthSquared > 0 ? Math.Max(0, Math.Min(1, ((rel - linear.StartPoint) * run) / run.LengthSquared)) : 0;
                GradientStop? below = null, above = null;
                foreach (GradientStop stop in linear.GradientStops)
                {
                    if (stop.Offset <= t && (below == null || stop.Offset >= below.Offset)) below = stop;
                    if (stop.Offset >= t && (above == null || stop.Offset < above.Offset)) above = stop;
                }
                if (below == null) c = above!.Color;
                else if (above == null || above.Offset <= below.Offset) c = below.Color;
                else
                {
                    double k = (t - below.Offset) / (above.Offset - below.Offset);
                    byte Mix(byte a, byte b) => (byte)Math.Round(a + (b - a) * k);
                    c = Color.FromArgb(Mix(below.Color.A, above.Color.A), Mix(below.Color.R, above.Color.R),
                        Mix(below.Color.G, above.Color.G), Mix(below.Color.B, above.Color.B));
                }
            }
            else return null;
            return Color.FromArgb((byte)Math.Round(c.A * Math.Max(0, Math.Min(1, brush.Opacity))), c.R, c.G, c.B);
        }

        private static readonly DependencyPropertyKey FaceBleedPropertyKey = DependencyProperty.RegisterReadOnly(
            nameof(FaceBleed), typeof(Thickness), typeof(RetroTabBorder), new PropertyMetadata(new Thickness(0)));
        public static readonly DependencyProperty FaceBleedProperty = FaceBleedPropertyKey.DependencyProperty;
        /// <summary>
        /// How far the face's grain reaches out past each side, under the foot's curves (negative, for a Margin). The face
        /// beside the tab inside each curve is face too: a plain fill there showed as a flat patch in the middle of the
        /// grain around it. The child is clipped to the face plus those two stretches, so nothing else of it shows.
        /// </summary>
        public Thickness FaceBleed => GetValue(FaceBleedProperty) is Thickness bleed ? bleed : new Thickness(0);

        private bool Flares(out CornerRadius r, out Thickness b)
        {
            r = CornerRadius; b = BorderThickness;
            return !RetroBottomEdges && (r.TopLeft > 0 || r.TopRight > 0) && r.BottomLeft <= 0 && r.BottomRight <= 0
                   && b.Top > 0 && b.Left > 0 && b.Right > 0;
        }

        private void UpdateFaceBleed()
        {
            var bleed = Flares(out CornerRadius r, out _)
                ? new Thickness(FlareLeft && r.TopLeft >= 2 ? -r.TopLeft : 0, 0, FlareRight && r.TopRight >= 2 ? -r.TopRight : 0, 0)
                : new Thickness(0);
            if (FaceBleed != bleed) SetValue(FaceBleedPropertyKey, bleed);
        }

        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property == CornerRadiusProperty || e.Property == BorderThicknessProperty || e.Property == FlareLeftProperty
                || e.Property == FlareRightProperty || e.Property == RetroBottomEdgesProperty)
                UpdateFaceBleed();
        }

        /// <summary>
        /// The foot's curve reaches past the tab into its neighbors. Only the tab's own rectangle takes the pointer, so a
        /// click on the neighbor's close button or title at the foot reaches the neighbor.
        /// </summary>
        protected override HitTestResult? HitTestCore(PointHitTestParameters hitTestParameters)
            => new Rect(RenderSize).Contains(hitTestParameters.HitPoint) ? base.HitTestCore(hitTestParameters) : null;

        private static Geometry TopRounded(Rect rect, double left, double right)
        {
            left = Math.Min(left, Math.Min(rect.Width / 2, rect.Height));
            right = Math.Min(right, Math.Min(rect.Width / 2, rect.Height));
            var shape = new StreamGeometry();
            using (StreamGeometryContext c = shape.Open())
            {
                c.BeginFigure(new Point(rect.Left, rect.Bottom), isFilled: true, isClosed: true);
                c.LineTo(new Point(rect.Left, rect.Top + left), true, false);
                if (left > 0) c.ArcTo(new Point(rect.Left + left, rect.Top), new Size(left, left), 0, false, SweepDirection.Clockwise, true, false);
                c.LineTo(new Point(rect.Right - right, rect.Top), true, false);
                if (right > 0) c.ArcTo(new Point(rect.Right, rect.Top + right), new Size(right, right), 0, false, SweepDirection.Clockwise, true, false);
                c.LineTo(new Point(rect.Right, rect.Bottom), true, false);
            }
            shape.Freeze();
            return shape;
        }

        private void DrawRetroBottomEdges(DrawingContext dc)
        {
            int w = (int)Math.Round(RenderSize.Width), h = (int)Math.Round(RenderSize.Height);
            if (w < 6 || h < 4) return;
            // Drawn in screen orientation: undo the template's flip. On whole pixels the flip is undone line by line.
            if (_retro == null) dc.PushTransform(new MatrixTransform(1, 0, 0, -1, 0, h));
            Brush light = (TryFindResource("BevelLightBrush") as Brush) ?? Brushes.White;
            Brush shadow = (TryFindResource("BevelDarkBrush") as Brush) ?? Brushes.Gray;
            Brush dark = (TryFindResource("BevelOuterDarkBrush") as Brush) ?? Brushes.Black;
            Brush face = (TryFindResource("BackgroundBrush") as Brush) ?? Brushes.Silver;
            void Px(Brush b, int x, int y, int cw = 1, int ch = 1) =>
                dc.DrawRectangle(b, null, _retro == null ? new Rect(x, y, cw, ch) : _retro.Place(new Rect(x, h - y - ch, cw, ch)));

            // Cut corners show the strip behind the tab.
            Px(face, 0, h - 2, 1, 2); Px(face, 1, h - 1);
            Px(face, w - 1, h - 2, 1, 2); Px(face, w - 2, h - 1);
            if (PageEdgeLeft)
            {
                Brush inner = (TryFindResource("BevelInnerLightBrush") as Brush) ?? Brushes.Gainsboro;
                Px(shadow, 0, 0, 1, h - 2);       // the page's gray rule
                Px(light, 1, 0, 1, h - 2);        // its white line
                Px(inner, 2, 0, 1, h - 2);        // its #dfdfdf line
                Px(shadow, 1, h - 2);             // the rule's diagonal into the foot
            }
            else
            {
                Px(light, 0, 0, 1, h - 2);        // left highlight
                Px(light, 1, h - 2);              // its diagonal into the foot
            }
            Px(shadow, w - 2, 0, 1, h - 2);       // right, inner
            Px(dark, w - 1, 0, 1, h - 2);         // right, outer
            Px(shadow, 2, h - 2, w - 4, 1);       // foot, inner
            Px(dark, 2, h - 1, w - 4, 1);         // foot, outer
            Px(dark, w - 2, h - 2);               // the shadow's diagonal
            if (_retro == null) dc.Pop();
        }
    }
}
