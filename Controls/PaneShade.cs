#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
#if NET48 || WINDOWS
using BorderBase = System.Windows.Controls.Border;
#else
using BorderBase = KillerFamily.Compat.DrawnBorder;   // Avalonia seals its own Border's drawing
#endif

namespace KillerPDF.Controls
{
    /// <summary>
    /// The shadow of a page and the tab that is open on it, or the two, one beside it and one above. They are one raised piece, so one shadow of one strength runs
    /// around all of it, as dark as PaneShadowEffect is beside a pane. The light comes from above, so only the top of a tab above its
    /// page is lighter, and the sides ease into that around the corners.
    /// Put it behind the page and the tabs, over what the shadow falls on, with the page's area and corners, and give the page
    /// itself no effect. The open tab is found by where it stands: its foot is on one of this area's edges.
    /// A theme without soft shadows (98SE) shows nothing. Trash Polka shows the theme's own, around the page alone.
    /// </summary>
    public sealed class PaneShade : BorderBase
    {
        /// <summary>How far the shadow reaches.</summary>
        public const int Reach = 12;

        /// <summary>How much of the shadow is left over the top of a tab that stands above its page.</summary>
        private const double OverTop = 1.0 / 3;
        private const double Everywhere = 20000;

        // On Linux a stroke that fades comes out a little darker than it should, and twelve of them add up.
#if NET48 || WINDOWS
        private const double Rounding = 0;
#else
        private const double Rounding = 0.15 / 255;
#endif

        /// <summary>The page's corners.</summary>
        public static readonly DependencyProperty CornersProperty = DependencyProperty.Register(
            nameof(Corners), typeof(CornerRadius), typeof(PaneShade), new PropertyMetadata(new CornerRadius(0), OnChanged));
        public CornerRadius Corners { get => GetValue(CornersProperty) is CornerRadius corners ? corners : default; set => SetValue(CornersProperty, value); }

        private static readonly DependencyProperty ShadowProperty = DependencyProperty.Register(
            "Shadow", typeof(object), typeof(PaneShade), new PropertyMetadata(null, OnChanged));

        // A Windows contrast theme sets this to 0 and leaves the effect in place.
        private static readonly DependencyProperty StrengthProperty = DependencyProperty.Register(
            "Strength", typeof(double), typeof(PaneShade), new PropertyMetadata(0.0, OnChanged));

        // Trash Polka. Its window is black, so a shadow shows only on the red ink, and it stays as the theme has it.
        private static readonly DependencyProperty MotifProperty = DependencyProperty.Register(
            "Motif", typeof(object), typeof(PaneShade), new PropertyMetadata(null, OnChanged));

#if NET48 || WINDOWS
        private const SweepDirection Against = SweepDirection.Counterclockwise;
#else
        private const SweepDirection Against = SweepDirection.CounterClockwise;
#endif

        [ThreadStatic] private static List<FrameworkElement>? _tabs;

        private readonly Border _own = new();
        private List<Stand> _open = [];

        public PaneShade()
        {
            IsHitTestVisible = false;
            _own.SetResourceReference(Border.BackgroundProperty, "ContentPaneBrush");
            Child = _own;
            this.SetResourceReference(ShadowProperty, "PaneShadowEffect");
            this.SetResourceReference(StrengthProperty, "PaneShadowOpacity");
            this.SetResourceReference(MotifProperty, "ThemeMotif");
            Loaded += (_, _) =>
            {
                LayoutUpdated -= OnLayoutUpdated;
                LayoutUpdated += OnLayoutUpdated;
                Listen(Top());
                FindTabs();
            };
            Unloaded += (_, _) => { LayoutUpdated -= OnLayoutUpdated; Listen(null); StopWatching(); };
            Refresh();
        }

        /// <summary>Has the page's shadow run around this tab while it is open.</summary>
        internal static void Follow(FrameworkElement tab)
        {
            tab.Loaded += (_, _) =>
            {
                if ((_tabs ??= []).Contains(tab)) return;
                _tabs.Add(tab);
                tab.InvalidateArrange();   // the page looks for its tab after every layout pass
            };
            // A tab that moves to another place says that it has left after it says that it is there.
            tab.Unloaded += (_, _) => { if (!tab.IsLoaded) _tabs?.Remove(tab); };
        }

        private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => (d as PaneShade)?.Refresh();

        private DropShadowEffect? Shadow => GetValue(StrengthProperty) is double strength && strength > 0 ? GetValue(ShadowProperty) as DropShadowEffect : null;

        private void Refresh()
        {
            if (_own is null) return;   // a value arrived while the parts were still being built
            bool own = GetValue(MotifProperty) is true && Shadow is not null;
            _own.CornerRadius = Corners;
            _own.Effect = own ? Shadow : null;
            _own.Visibility = own ? Visibility.Visible : Visibility.Collapsed;
            InvalidateVisual();
        }

        private void OnLayoutUpdated(object? sender, EventArgs e)
        {
            FindTabs();
            if (_tabs is { Count: > 0 }) Watch();
        }

        // A tab that is dragged, or glides to its new place, moves by its transform, and nothing says so. Both begin with the
        // mouse or a layout pass, so for a few frames after either the tabs are looked up again, as long as one still moves.
        private const int Frames = 12;
        private int _frames;
        private UIElement? _top;

        private UIElement Top()
        {
            UIElement top = this;
            for (DependencyObject? part = this; part is not null; part = VisualTreeHelper.GetParent(part)) if (part is UIElement element) top = element;
            return top;
        }

        private void Listen(UIElement? top)
        {
            if (_top is not null) _top.PreviewMouseMove -= OnMouseMove;
            _top = top;
            if (_top is not null) _top.PreviewMouseMove += OnMouseMove;
        }

        private void OnMouseMove(object sender, System.Windows.Input.MouseEventArgs e) { if (_open.Count > 0) Watch(); }

        private void Watch()
        {
            if (_frames == 0) CompositionTarget.Rendering += OnFrame;
            _frames = Frames;
        }

        private void StopWatching()
        {
            if (_frames > 0) CompositionTarget.Rendering -= OnFrame;
            _frames = 0;
        }

        private void OnFrame(object? sender, EventArgs e)
        {
            var before = _open;
            FindTabs();
            if (!ReferenceEquals(before, _open)) _frames = Frames;
            else if (--_frames == 0) CompositionTarget.Rendering -= OnFrame;
        }

        private void FindTabs()
        {
            var found = new List<Stand>();
            if (_tabs is not null && ActualWidth > 0 && ActualHeight > 0)
                foreach (FrameworkElement tab in _tabs)
                    if (tab.IsVisible && tab is IOpenTab { Face: { } face } && Window.GetWindow(tab) == Window.GetWindow(this) && StandOf(tab, face) is { } stand)
                        found.Add(stand);
            if (found.SequenceEqual(_open)) return;
            _open = found;
            InvalidateVisual();
        }

        /// <summary>Where a tab stands on this page, or null when its foot is on none of the page's edges.</summary>
        private Stand? StandOf(FrameworkElement tab, TabFace face)
        {
            const double near = 6;   // a tab laps over the page's line, or ends just short of it off 100%
            Point start, end, far;
            try
            {
                var here = tab.TransformToVisual(this);
                (start, end, far) = (here.Transform(face.Start), here.Transform(face.End), here.Transform(face.Far));
            }
            catch (InvalidOperationException) { return null; }   // not in the same tree
            double width = ActualWidth, height = ActualHeight;
            bool level = Math.Abs(start.Y - end.Y) < Math.Abs(start.X - end.X);
            double foot = level ? start.Y : start.X, away = level ? far.Y : far.X, length = level ? height : width, across = level ? width : height;
            double low = level ? Math.Min(start.X, end.X) : Math.Min(start.Y, end.Y), high = level ? Math.Max(start.X, end.X) : Math.Max(start.Y, end.Y);
            // A tab can stick out past the page's side, as long as it stands on the page too. One that is all beside it is a neighbor's.
            if (high <= near || low >= across - near) return null;
            double edge = Math.Abs(foot) <= near && away < 0 ? 0 : Math.Abs(foot - length) <= near && away > length ? length : double.NaN;
            if (double.IsNaN(edge)) return null;
            // A strip that scrolls shows only a part of the tab, or nothing. The far side of a tab that shows whole keeps its shadow.
            var (from, to) = Shown(tab, level);
            if (high <= from + 0.5 || low >= to - 0.5) return null;
            if (from <= low + 0.5) from = double.NegativeInfinity;
            if (to >= high - 0.5) to = double.PositiveInfinity;
            // The foot goes onto the page's edge itself, so tab and page are one shape. What sticks out ends where the tab does.
            double? under = low < -0.5 || high > across + 0.5 ? Math.Max(0, edge == 0 ? foot : length - foot) : null;
            return new Stand(under,from, to, level ? new Point(start.X, edge) : new Point(edge, start.Y), level ? new Point(end.X, edge) : new Point(edge, end.Y),
                Math.Abs(away - edge), level, edge == 0, face.StartCorner, face.EndCorner, face.StartCurve, face.EndCurve);
        }

        /// <summary>The stretch along the page's edge that everything the tab is in lets it show in.</summary>
        private (double From, double To) Shown(FrameworkElement tab, bool level)
        {
            double from = double.NegativeInfinity, to = double.PositiveInfinity;
            for (DependencyObject? part = VisualTreeHelper.GetParent(tab); part is not null; part = VisualTreeHelper.GetParent(part))
            {
                if (part is not FrameworkElement { ActualWidth: > 0 } clip || !(clip is ScrollContentPresenter || clip.ClipToBounds)) continue;
                var here = clip.TransformToVisual(this);
                Point a = here.Transform(new Point(0, 0)), b = here.Transform(new Point(clip.ActualWidth, clip.ActualHeight));
                from = Math.Max(from, level ? Math.Min(a.X, b.X) : Math.Min(a.Y, b.Y));
                to = Math.Min(to, level ? Math.Max(a.X, b.X) : Math.Max(a.Y, b.Y));
            }
            return (from, to);
        }

        /// <summary>From and To are where a scrolling strip cuts the tab off, or endless where it doesn't. Under is how far the foot of a tab that
        /// sticks out past the page's side laps over the page's line, or null for a tab that stands wholly on the page.</summary>
        private sealed record Stand(double? Under, double From, double To, Point Start, Point End, double Tall, bool Level, bool First, double StartCorner, double EndCorner, double StartCurve, double EndCurve)
        {
            /// <summary>A tab above the page, whose top faces the light.</summary>
            public bool Lit => Level && First;
            public bool Apart => Lit || !double.IsInfinity(From) || !double.IsInfinity(To);
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            if (Shadow is not { } shadow || GetValue(MotifProperty) is true || !(ActualWidth > 0) || !(ActualHeight > 0)) return;
            // One layer, or on Linux each faint stroke rounds away to nothing on a nearly black window.
            drawingContext.PushOpacity(1);
            Geometry shape = Page(new Rect(0, 0, ActualWidth, ActualHeight), Corners);
            // A tab above the page has a part of its own for each corner, and one that its strip cuts off casts nothing beside the strip.
            Geometry? parts = null;
            foreach (Stand tab in _open) if (!tab.Apart) shape = new CombinedGeometry(GeometryCombineMode.Union, shape, Outline(tab));
            foreach (Stand tab in _open)
            {
                if (!tab.Apart) continue;
                Rect strip = Strip(tab);
                var both = new CombinedGeometry(GeometryCombineMode.Union, shape, Outline(tab));
                if (tab.Lit)
                {
                    double low = Math.Min(tab.Start.X, tab.End.X), high = Math.Max(tab.Start.X, tab.End.X), middle = Math.Min(Math.Max((low + high) / 2, strip.Left), strip.Right);
                    bool mirrored = tab.Start.X > tab.End.X;
                    Part(drawingContext, shadow, both, new Rect(strip.Left, strip.Top, middle - strip.Left, strip.Height), low, -tab.Tall, mirrored ? tab.EndCorner : tab.StartCorner, 1);
                    Part(drawingContext, shadow, both, new Rect(middle, strip.Top, strip.Right - middle, strip.Height), high, -tab.Tall, mirrored ? tab.StartCorner : tab.EndCorner, -1);
                }
                else Part(drawingContext, shadow, both, strip, 0, 0, 0, 0);
                Rect place = strip;
                if (tab.Under is { } lap)
                {
                    // Under the foot of what sticks out there is no page, so the shadow goes on there. The light doesn't reach it.
                    double deep = lap + Reach;
                    var under = tab.Level ? new Rect(strip.Left, tab.First ? strip.Bottom : strip.Top - deep, strip.Width, deep) : new Rect(tab.First ? strip.Right : strip.Left - deep, strip.Top, deep, strip.Height);
                    Part(drawingContext, shadow, both, under, 0, 0, 0, 0);
                    place.Union(under);
                }
                var shown = new RectangleGeometry(place);
                parts = parts is null ? shown : new CombinedGeometry(GeometryCombineMode.Union, parts, shown);
            }
            if (parts is not null)
                drawingContext.PushClip(new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(-Everywhere, -Everywhere, 2 * Everywhere, 2 * Everywhere)), parts));
            Around(drawingContext, shadow, shape, 0, 0, 0, 0);
            if (parts is not null) drawingContext.Pop();
            drawingContext.Pop();
        }

        private static void Part(DrawingContext drawingContext, DropShadowEffect shadow, Geometry shape, Rect area, double side, double top, double corner, int into)
        {
            if (!(area.Width > 0) || !(area.Height > 0)) return;
            drawingContext.PushClip(new RectangleGeometry(area));
            Around(drawingContext, shadow, shape, side, top, corner, into);
            drawingContext.Pop();
        }

        // Beyond the page's edge, as wide as the strip shows and as far as the tab's shadow reaches.
        private static Rect Strip(Stand tab)
        {
            double low = tab.Level ? Math.Min(tab.Start.X, tab.End.X) : Math.Min(tab.Start.Y, tab.End.Y), high = tab.Level ? Math.Max(tab.Start.X, tab.End.X) : Math.Max(tab.Start.Y, tab.End.Y);
            const double beside = Reach + 12;   // the shadow and the foot's curve
            double from = Math.Max(tab.From, low - beside), to = Math.Min(tab.To, high + beside), edge = tab.Level ? tab.Start.Y : tab.Start.X, far = tab.Tall + Reach;
            double start = tab.First ? edge - far : edge;
            return tab.Level ? new Rect(from, start, Math.Max(0, to - from), far) : new Rect(start, from, far, Math.Max(0, to - from));
        }

        // The shape again and again, each time a little less wide, adds up to a blurred edge. An effect would do the same, but
        // only around one element, and it is narrower on Linux.
        // With a corner given, the shadow eases across it from all of it beside the shape to what is left over the top: into is
        // 1 for a left corner and -1 for a right one.
        private static void Around(DrawingContext drawingContext, DropShadowEffect shadow, Geometry shape, double side, double top, double corner, int into)
        {
            Color color = shadow.Color;
            const int steps = 8;
            var light = new double[steps + 1];   // what the wider ones let through, as it came out in whole levels
            for (int step = 0; step <= steps; step++) light[step] = 1;
            for (int away = Reach; away >= 1; away--)
            {
                double dark = shadow.Opacity * Blurred((away - 0.5) / Spread(shadow.BlurRadius));
                Color Ink(int step, double share)
                {
                    double alpha = Math.Max(0, Math.Round(255 * (1 - (1 - share * dark) / light[step])));
                    light[step] = light[step] * (1 - alpha / 255) - (into == 0 || alpha == 0 ? 0 : Rounding);
                    return Color.FromArgb((byte)alpha, color.R, color.G, color.B);
                }
                Brush ink;
                if (into == 0) ink = new SolidColorBrush(Ink(0, 1));
                else
                {
                    // Straight through the corner's middle, from where the side ends to where the top begins.
                    double round = Math.Max(1, corner), x = side + into * round, y = top + round, half = round / 2;
                    var ease = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = Services.GradientPoint.Px(x - into * half, y + half), EndPoint = Services.GradientPoint.Px(x + into * half, y - half) };
                    for (int step = 0; step <= steps; step++)
                    {
                        double t = (double)step / steps;
                        ease.GradientStops.Add(new GradientStop(Ink(step, 1 - (1 - OverTop) * t * t * (3 - 2 * t)), t));
                    }
                    ink = ease;
                }
                ink.Freeze();
                var pen = new Pen(ink, 2 * away) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
                drawingContext.DrawGeometry(null, pen, shape);
            }
        }

        private static StreamGeometry Page(Rect area, CornerRadius corners)
        {
            double most = Math.Min(area.Width, area.Height) / 2;
            double a = Math.Min(corners.TopLeft, most), b = Math.Min(corners.TopRight, most), c = Math.Min(corners.BottomRight, most), d = Math.Min(corners.BottomLeft, most);
            var shape = new StreamGeometry();
            using (StreamGeometryContext g = shape.Open())
            {
                g.BeginFigure(new Point(area.Left + a, area.Top), isFilled: true, isClosed: true);
                g.LineTo(new Point(area.Right - b, area.Top), true, false);
                if (b > 0) g.ArcTo(new Point(area.Right, area.Top + b), new Size(b, b), 0, false, SweepDirection.Clockwise, true, false);
                g.LineTo(new Point(area.Right, area.Bottom - c), true, false);
                if (c > 0) g.ArcTo(new Point(area.Right - c, area.Bottom), new Size(c, c), 0, false, SweepDirection.Clockwise, true, false);
                g.LineTo(new Point(area.Left + d, area.Bottom), true, false);
                if (d > 0) g.ArcTo(new Point(area.Left, area.Bottom - d), new Size(d, d), 0, false, SweepDirection.Clockwise, true, false);
                g.LineTo(new Point(area.Left, area.Top + a), true, false);
                if (a > 0) g.ArcTo(new Point(area.Left + a, area.Top), new Size(a, a), 0, false, SweepDirection.Clockwise, true, false);
            }
            shape.Freeze();
            return shape;
        }

        /// <summary>The tab from one end of its foot around to the other, and a little way into the page, or as far as its foot goes when a part of
        /// it stands beside the page.</summary>
        private static StreamGeometry Outline(Stand tab)
        {
            Vector along = tab.End - tab.Start;
            double wide = along.Length, into = tab.Under ?? 2;
            along /= wide;
            Vector up = tab.Level ? new Vector(0, tab.First ? -1 : 1) : new Vector(tab.First ? -1 : 1, 0);
            Point At(double a, double b) => tab.Start + along * a + up * b;
            double most = Math.Min(wide / 2, tab.Tall / 2);
            double left = Math.Min(tab.StartCorner, most), right = Math.Min(tab.EndCorner, most), curveLeft = Math.Min(tab.StartCurve, most), curveRight = Math.Min(tab.EndCurve, most);
            bool turned = along.X * up.Y - along.Y * up.X > 0;
            SweepDirection outer = turned ? Against : SweepDirection.Clockwise, inner = turned ? SweepDirection.Clockwise : Against;
            var shape = new StreamGeometry();
            using (StreamGeometryContext g = shape.Open())
            {
                g.BeginFigure(At(-curveLeft, -into), isFilled: true, isClosed: true);
                g.LineTo(At(-curveLeft, 0), true, false);
                if (curveLeft > 0) g.ArcTo(At(0, curveLeft), new Size(curveLeft, curveLeft), 0, false, inner, true, false);
                g.LineTo(At(0, tab.Tall - left), true, false);
                if (left > 0) g.ArcTo(At(left, tab.Tall), new Size(left, left), 0, false, outer, true, false);
                g.LineTo(At(wide - right, tab.Tall), true, false);
                if (right > 0) g.ArcTo(At(wide, tab.Tall - right), new Size(right, right), 0, false, outer, true, false);
                g.LineTo(At(wide, curveRight), true, false);
                if (curveRight > 0) g.ArcTo(At(wide + curveRight, 0), new Size(curveRight, curveRight), 0, false, inner, true, false);
                g.LineTo(At(wide + curveRight, -into), true, false);
            }
            shape.Freeze();
            return shape;
        }

        /// <summary>The standard deviation of an effect's blur.</summary>
        private static double Spread(double radius) => 0.2887 * radius + 0.5;

        /// <summary>What is left of a blurred edge's darkness this many standard deviations out: half at the edge itself.</summary>
        private static double Blurred(double away)
        {
            double t = 1 / (1 + 0.2316419 * away);
            return 0.3989423 * Math.Exp(-away * away / 2) * t * (0.3193815 + t * (-0.3565638 + t * (1.7814779 + t * (-1.8212560 + t * 1.3302744))));
        }
    }

    /// <summary>
    /// The raised edge of a Windows 98 page, two lines a side: white, then light gray at the top and left, black, then dark gray at
    /// the right and foot. Lay it over the page, as large as the page, with the page's own line hidden or under it. It draws nothing
    /// outside 98SE and takes no clicks. SideTabs has it already.
    /// </summary>
    public sealed class RaisedEdge : Grid
    {
        public RaisedEdge()
        {
            IsHitTestVisible = false;
            this.SetResourceReference(UIElement.VisibilityProperty, "RetroTabJoinVisibility");
            // The dark line of each pair comes last, because the corners they share are dark.
            Line("BevelLightBrush", new Thickness(1, 1, 0, 0), 0);
            Line("BevelOuterDarkBrush", new Thickness(0, 0, 1, 1), 0);
            Line("BevelInnerLightBrush", new Thickness(1, 1, 0, 0), 1);
            Line("BevelDarkBrush", new Thickness(0, 0, 1, 1), 1);
        }

        private void Line(string brush, Thickness sides, double inside)
        {
            var line = new Border { BorderThickness = sides, Margin = new Thickness(inside) };
            line.SetResourceReference(Border.BorderBrushProperty, brush);
            Children.Add(line);
        }

#if NET48 || WINDOWS
        // WPF keeps a border's pens from the last monitor until its thickness changes.
        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            foreach (Border line in Children)
            {
                Thickness sides = line.BorderThickness;
                line.BorderThickness = default;
                line.BorderThickness = sides;
            }
            InvalidateMeasure();
        }
#endif

        // The inner lines stand on whole pixels, the same ones on Windows and Linux, which round a margin each in their own way. WPF
        // rounds the two together, or in an older program not at all, and then a row of the page can show between the two dark lines.
        protected override Size MeasureOverride(Size constraint)
        {
            double display = VisualTreeHelper.GetDpi(this).DpiScaleX, near = 1, far = 1;
            if (UseLayoutRounding) (near, far) = (Math.Round(display) / display, Math.Ceiling(display - 0.5) / display);
            foreach (Border line in Children)
                if (line.Margin.Left > 0) line.Margin = new Thickness(near, near, far, far);
            return base.MeasureOverride(constraint);
        }
    }

    /// <summary>A tab whose page's shadow runs around it. Says where its face is, or null while it is closed.</summary>
    internal interface IOpenTab
    {
        TabFace? Face { get; }
    }

    /// <summary>
    /// An open tab's face in the tab's own units: its foot from one end to the other, and the far corner over the first end.
    /// The corners are the far ones, and the curves are those at the foot, 0 for a side that runs straight into the page.
    /// </summary>
    internal sealed record TabFace(Point Start, Point End, Point Far, double StartCorner, double EndCorner, double StartCurve, double EndCurve);
}
