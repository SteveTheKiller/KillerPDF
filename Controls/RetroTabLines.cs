using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace KillerPDF.Controls
{
    /// <summary>
    /// Where a 98SE tab's lines go when one unit isn't a whole number of pixels (an app size of 110% or 125%). A Windows 98
    /// edge is several lines side by side. Rounded one by one they come out one or two pixels thick, or leave a gap between
    /// them. So each is counted in whole lines from the edge it belongs to: the tab's own sides and top, and the card's edge
    /// at the tab's foot. At a whole scale nothing here is used.
    /// </summary>
    internal sealed class RetroGrid
    {
        private const double Near = 3.4;   // lines this many units from an edge belong to it

        private readonly double _scaleX, _scaleY, _left, _top;   // the drawn element's units in pixels
        private readonly double[] _columns, _rows;
        private readonly int _line;
        private readonly bool _overCard;     // the first two rows are the card's
        private readonly double _cardUnit;   // the card's units in pixels: it doesn't grow with the app size

        private RetroGrid(Map map, double[] columns, double[] rows, double cardUnit)
        {
            (_overCard, _cardUnit) = (cardUnit > 0, cardUnit);
            (_scaleX, _scaleY, _left, _top, _columns, _rows) = (map.ScaleX, map.ScaleY, map.Left, map.Top, columns, rows);
            _line = Math.Max(1, (int)Math.Abs(map.ScaleX));   // one pixel up to 200%, as the card's own frame has it
        }

        // An element's units and its corner, in pixels.
        private readonly record struct Map(double ScaleX, double ScaleY, double Left, double Top);

        /// <summary>The pixels under an element, or null at a whole scale and while it isn't on screen.</summary>
        internal static RetroGrid? For(FrameworkElement element, FrameworkElement? tab, FrameworkElement? card)
        {
            if (Pixels(element) is not { } map || Math.Abs(map.ScaleX - Math.Round(map.ScaleX)) < 0.001) return null;
            double[] columns = [], rows = [];
            double cardUnit = 0;
            // The card comes first: a tab ends on the card's edge, not on a row of its own.
            foreach (FrameworkElement? edge in new[] { card, tab })
                if (edge is { ActualWidth: > 0, ActualHeight: > 0 } && Pixels(edge) is { } at)
                {
                    if (ReferenceEquals(edge, card)) cardUnit = at.ScaleY;
                    columns = [.. columns, at.Left, at.Left + edge.ActualWidth * at.ScaleX];
                    rows = [.. rows, at.Top, at.Top + edge.ActualHeight * at.ScaleY];
                }
            return new RetroGrid(map, columns, rows, cardUnit);
        }

        /// <summary>An area in the element's units, moved onto whole pixels.</summary>
        internal Rect Place(Rect area)
        {
            double left = Snap(_left + area.Left * _scaleX, _columns, Math.Abs(_scaleX)), right = Snap(_left + area.Right * _scaleX, _columns, Math.Abs(_scaleX));
            double top = Snap(_top + area.Top * _scaleY, _rows, Math.Abs(_scaleY)), bottom = Snap(_top + area.Bottom * _scaleY, _rows, Math.Abs(_scaleY));
            return new Rect(new Point((left - _left) / _scaleX, (top - _top) / _scaleY), new Point((right - _left) / _scaleX, (bottom - _top) / _scaleY));
        }

        /// <summary>The stretch from the foot of the open tab's face to where the page's own two edge lines end, on whole pixels and
        /// inside the tab's sides, as the kit's TabSurfaceBorder has it. Null when the face covers them, and for tabs under the page.</summary>
        internal Rect? OverPage(Rect face)
        {
            if (!_overCard || _scaleY <= 0) return null;
            double foot = Snap(_top + face.Bottom * _scaleY, _rows, _scaleY), end = Math.Ceiling(Math.Round(_rows[0] + 2 * _cardUnit, 2));
            if (end <= foot) return null;
            Rect placed = Place(face);
            double side = 2 * _line / Math.Abs(_scaleX);
            return placed.Width <= 2 * side ? null : new Rect(placed.Left + side, (foot - _top) / _scaleY, placed.Width - 2 * side, (end - foot) / _scaleY);
        }

        /// <summary>Where the tab's sides are in the element's units, or null without a tab in the window.</summary>
        internal (double Left, double Right)? TabSides => _columns.Length == 4 ? ((_columns[2] - _left) / _scaleX, (_columns[3] - _left) / _scaleX) : null;

        private double Snap(double at, double[] edges, double scale)
        {
            foreach (double edge in edges)
                // Half a line always goes the same way, so two lines beside each other never land on one row or leave one open.
                if (Math.Abs(at - edge) <= Near * scale) return Math.Floor(edge + 0.5) + Math.Floor((at - edge) / scale + 0.500001) * _line;
            return Math.Floor(at + 0.5);
        }

        internal bool Same(RetroGrid? other) => other != null && _scaleX == other._scaleX && _scaleY == other._scaleY && _left == other._left && _top == other._top
            && _columns.AsSpan().SequenceEqual(other._columns) && _rows.AsSpan().SequenceEqual(other._rows);

        private static Map? Pixels(FrameworkElement element)
        {
            if (PresentationSource.FromVisual(element) is not { RootVisual: { } root, CompositionTarget: { } target }) return null;
            try
            {
                GeneralTransform map = element.TransformToAncestor(root);
                Point origin = map.Transform(new Point(0, 0)), along = map.Transform(new Point(1, 0)), down = map.Transform(new Point(0, 1));
                double x = target.TransformToDevice.M11, y = target.TransformToDevice.M22;
                var at = new Map((along.X - origin.X) * x, (down.Y - origin.Y) * y, origin.X * x, origin.Y * y);
                return along.Y == origin.Y && down.X == origin.X && at.ScaleX != 0 && at.ScaleY != 0 ? at : null;   // squashed or turned
            }
            catch (InvalidOperationException) { return null; }   // not in the same tree yet
        }
    }

    /// <summary>
    /// The band the tabs stand in. Off 100% its height isn't a whole number of pixels and its place is, so WPF cut everything off at
    /// the band's foot, and with it 98SE's white line, which lies over the page's first rows. The sides are cut as before.
    /// </summary>
    public sealed class TabStripBand : Border
    {
#if NET48 || WINDOWS
        protected override Geometry? GetLayoutClip(Size layoutSlotSize)
        {
            if (base.GetLayoutClip(layoutSlotSize) is not { Bounds: { IsEmpty: false } cut }) return null;
            return new RectangleGeometry(new Rect(cut.X, cut.Y - 4, cut.Width, cut.Height + 8));
        }
#endif
    }

    /// <summary>
    /// One set of a 98SE tab's lines, or a piece of the line at the tabs' foot. A Border, but off 100% its lines are whole
    /// pixels and stay beside each other (<see cref="RetroGrid"/>).
    /// </summary>
    public sealed class RetroTabLines : Border
    {
        private RetroGrid? _grid;

        public RetroTabLines()
        {
            // The strip's own snapping comes down to its lines. It would move a line that already stands on whole pixels up by a part of one.
            SnapsToDevicePixels = false;
            // The tab can move without this being laid out again (the app size, the window).
            Loaded += (_, _) => { LayoutUpdated -= OnLayoutUpdated; LayoutUpdated += OnLayoutUpdated; OnLayoutUpdated(null, EventArgs.Empty); };
            Unloaded += (_, _) => LayoutUpdated -= OnLayoutUpdated;
        }

        /// <summary>The open tab and the card these lines keep to, for the line at the tabs' foot. Lines inside a tab find both.</summary>
        internal void Follow(FrameworkElement? tab, FrameworkElement? card)
        {
            (_tab, _card) = (tab, card);
            InvalidateVisual();
        }

        /// <summary>Off 100%, the line at the tabs' foot leaves out the stretch under the open tab. The strip ends inside a pixel there,
        /// so the tab can't cover all of it.</summary>
        public bool BreaksAtTab { get; set; }

        private FrameworkElement? _tab, _card;

        private RetroGrid? Grid()
        {
            for (DependencyObject? d = VisualTreeHelper.GetParent(this); d != null; d = VisualTreeHelper.GetParent(d))
                if (d is RetroTabBorder tab) return RetroGrid.For(this, tab, tab.FootEdge);
            return _card == null ? null : RetroGrid.For(this, _tab, _card);
        }

        private void OnLayoutUpdated(object? sender, EventArgs e)
        {
            if (!IsVisible) return;
            RetroGrid? now = Grid();
            if (now == null ? _grid != null : !now.Same(_grid)) InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            _grid = Grid();
            if (_grid == null) { base.OnRender(drawingContext); return; }
            double w = RenderSize.Width, h = RenderSize.Height;
            Thickness b = BorderThickness;
            void Fill(Brush? brush, double x, double y, double wide, double high)
            {
                if (brush != null && wide > 0 && high > 0) drawingContext.DrawRectangle(brush, null, _grid.Place(new Rect(x, y, wide, high)));
            }
            if (BreaksAtTab && _grid.TabSides is var (from, to))
            {
                Fill(Background, 0, 0, Math.Min(from, w), h);
                Fill(Background, Math.Max(to, 0), 0, w - Math.Max(to, 0), h);
            }
            else Fill(Background, 0, 0, w, h);
            Fill(BorderBrush, 0, 0, b.Left, h);
            Fill(BorderBrush, w - b.Right, 0, b.Right, h);
            Fill(BorderBrush, 0, 0, w, b.Top);
            Fill(BorderBrush, 0, h - b.Bottom, w, b.Bottom);
        }
    }
}
