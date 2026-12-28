#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Threading;
#if NET48 || WINDOWS
using BorderBase = System.Windows.Controls.Border;
#else
using BorderBase = KillerFamily.Compat.DrawnBorder;   // Avalonia seals its own Border's drawing
#endif

namespace KillerFamily.Controls
{
    /// <summary>
    /// A tile's shortcut line: the keys in brackets, and a long chord ("Ctrl+Alt+Shift+Left") split after the
    /// plus nearest its middle onto two lines, so the shortcut never sets the tile's width or gets cut off.
    /// Short chords like "Ctrl+Shift+G" stay on one line.
    /// </summary>
    public sealed class TileKeysConverter : IValueConverter
    {
        public static readonly TileKeysConverter Instance = new();
        private const int OneLine = 14;

        public static string Format(string? keys)
        {
            if (string.IsNullOrEmpty(keys)) return string.Empty;
            if (keys!.Length <= OneLine) return "(" + keys + ")";
            int best = -1;
            for (int i = 0; i < keys.Length - 1; i++)
                if (keys[i] == '+' && (best < 0 || Math.Abs(i + 1 - keys.Length / 2.0) < Math.Abs(best + 1 - keys.Length / 2.0))) best = i;
            return best < 0 ? "(" + keys + ")" : "(" + keys.Substring(0, best + 1) + "\n" + keys.Substring(best + 1) + ")";
        }

        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Format(value as string);
        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
    }

    /// <summary>One quick button on a card strip: an MDL2 glyph over a short caption. Tip is the
    /// full action name; Gesture, when the action has a shortcut, is added to the tooltip (the
    /// family shortcut rule).</summary>
    public sealed record CardAction(string Glyph, string Caption, string Tip, string? Gesture, Action Run, bool Enabled = true)
    {
        /// <summary>An icon the kit draws in the glyph's place, as on a tile (CardTile.Drawing).</summary>
        public IconDrawing Drawing { get; init; }
    }

    /// <summary>The icons that Segoe MDL2 Assets doesn't have and the kit draws itself (DrawnIcon).</summary>
    public enum IconDrawing
    {
        None,
        /// <summary>Left and right change places: a picture and its mirror image, side by side.</summary>
        FlipHorizontal,
        /// <summary>Top and bottom change places: a picture and its mirror image, one above the other.</summary>
        FlipVertical,
        /// <summary>Settings of something that is kept over time: the Settings gear with the History icon's hands in its middle.</summary>
        GearClock,
        /// <summary>A numbered list, or line numbers: two lines that begin with a 1 and a 2.</summary>
        NumberedLines,
        /// <summary>A line that bends: an arc with a handle at both ends.</summary>
        ArcLine,
        /// <summary>Half a turn: a page whose letter stands on its head.</summary>
        UpsideDown,
        /// <summary>As wide as what is in it: an arrow both ways between two edges.</summary>
        FitWidth,
        /// <summary>Record: a red dot in a ring. The ring has the glyph's color, and the dot stays red in every theme.</summary>
        RecordDot,
        /// <summary>A map of blocks told apart by color: one filled, one half filled, and one empty.</summary>
        MapBlocks,
        /// <summary>Trust taken back: the Trust shield with a line through it.</summary>
        ShieldOff,
        /// <summary>Spelling: the letters abc over a check mark. The icon font of Windows 10 before version 2004 has none.</summary>
        Spelling,
        /// <summary>The PC's power: a mains plug with its cord.</summary>
        Plug,
        /// <summary>A bar put out of sight: a window whose top bar is only dashes.</summary>
        HideBar,
        // The next four are in the icon font of Windows 11, as ED1A, E7C2, F012 and EDE0. Nothing proves them for Windows 10,
        // where a missing one is an empty box, so they are drawn. Don't go back to the font for them.
        /// <summary>Hidden: a crossed-out eye.</summary>
        EyeOff,
        /// <summary>Move: an arrow each way.</summary>
        MoveArrows,
        /// <summary>Size: an arrow from corner to corner with a head at both ends. The font's own Size icon doesn't say resize.</summary>
        ResizeArrow,
        /// <summary>Full screen: four corners that point outward. The font's own icon is an arrow like the one for Size, and the two
        /// stand side by side on the window card.</summary>
        FourCorners,
        // Arranging, from AlignLeft to FitSize. The font's own icons for it are an empty page with two or three marks, which
        // doesn't say what the button does.
        /// <summary>Line up on the left: two bars that begin at a line.</summary>
        AlignLeft,
        /// <summary>Line up on the middle, across: two bars with a line down through both.</summary>
        AlignCenter,
        /// <summary>Line up on the right.</summary>
        AlignRight,
        /// <summary>Line up at the top: two bars that hang from a line.</summary>
        AlignTop,
        /// <summary>Line up on the middle, up and down: two bars with a line across both.</summary>
        AlignMiddle,
        /// <summary>Line up at the bottom.</summary>
        AlignBottom,
        /// <summary>Make equally high: two boxes and the measure of their height.</summary>
        SameHeight,
        /// <summary>Make equally wide: two boxes and the measure of their width.</summary>
        SameWidth,
        /// <summary>As high as what is in it: an arrow both ways between a line above and one below.</summary>
        FitHeight,
        /// <summary>The same space between all of them, across: two boxes between three lines.</summary>
        SpreadAcross,
        /// <summary>The same space between all of them, up and down.</summary>
        SpreadDown,
        /// <summary>More space between them, across: two arrows that push two lines apart.</summary>
        MoreSpaceAcross,
        /// <summary>Less space between them, across: two arrows that push at a line from both sides.</summary>
        LessSpaceAcross,
        /// <summary>More space between them, up and down.</summary>
        MoreSpaceDown,
        /// <summary>Less space between them, up and down.</summary>
        LessSpaceDown,
        /// <summary>Make equally large: two boxes that are the same.</summary>
        SameSize,
        /// <summary>As large as what is in it: a box with an arrow from corner to corner.</summary>
        FitSize,
        /// <summary>A zip archive: a folder with a zipper.</summary>
        ZippedFolder,
        /// <summary>Text with a line through it.</summary>
        Strikethrough,
        /// <summary>Groups of notes: a stack of notes.</summary>
        Groups,
        /// <summary>Where groups are managed: the stack of notes with a pencil.</summary>
        GroupsEdit,
        /// <summary>Line numbers: a 1 and a 2 in a gutter, and lines of text beside it.</summary>
        LineNumbers,
        /// <summary>Copy a link: the Copy icon's two pages with a chain in front. On 16 of the screen's pixels or fewer the chain
        /// would be a smudge, so there it is the two pages alone.</summary>
        CopyLink,
    }

    /// <summary>One chip or segment on a card row. On is its current state.</summary>
    public sealed record CardChoice(string Text, string Tip, string? Gesture, bool On, Action Run, bool Enabled = true);

    /// <summary>
    /// One tile of a card strip (TileStrip): an MDL2 glyph over a caption, the family card style. Caption is the
    /// full name (tooltip and accessible name); Shown, when set, is the shorter text drawn under the glyph.
    /// Keys is the shortcut as it reads ("Ctrl+C"), drawn on the tile's second line while shortcuts show in menus.
    /// Mirror flips the glyph left to right. Flyout: the tile opens these rows beside itself instead of acting.
    /// FlyoutTiles: the tile opens these groups of tiles beside itself instead, as a small card on the family grid
    /// (three across, one group per row), for a set of related actions too long for rows. A tile with both opens
    /// one flyout: the rows as a list above the tiles.
    /// Checked: an on/off command, filled while on. KeepsOpen: the tile flips in place and the card stays open.
    /// GlyphColor: the glyph drawn in this color instead of the theme's, for a tile whose icon is a status light.
    /// Drawing: an icon the icon font doesn't have, shown in the glyph's place. The glyph still names the tile.
    /// </summary>
    public sealed record CardTile(string Glyph, string Caption, string? Keys, Action? Run, bool Mirror = false, bool Enabled = true)
    {
        public string? Shown { get; init; }
        /// <summary>The tooltip, when the app words its shortcut hints its own way; otherwise "Caption (Keys)".</summary>
        public string? Hint { get; init; }
        public IList<object>? Flyout { get; init; }
        public IReadOnlyList<IReadOnlyList<CardTile>>? FlyoutTiles { get; init; }
        public bool? Checked { get; init; }
        public bool KeepsOpen { get; init; }
        public Brush? GlyphColor { get; init; }
        public IconDrawing Drawing { get; init; }
        /// <summary>The tile's stable name for a customized card (CardEdit). Defaults to the glyph, plus "~" when
        /// mirrored, which is unique on a card because two tiles never share a glyph unless one is mirrored.</summary>
        public string? Id { get; init; }
        internal string Key => Id ?? (Glyph + (Mirror ? "~" : ""));
    }

    /// <summary>
    /// An icon the kit draws because the icon font has none like it, 16 by 16 like the glyphs beside it. It is worked out in
    /// the screen's own pixels at every scale, so its straight lines are never blurred and are as thick as a glyph's. On a
    /// card tile set CardTile.Drawing. In XAML use DrawnIconHolder. As a menu row's icon, put one in MenuItem.Icon: it has the color of the text around it
    /// until BorderBrush says another.
    /// </summary>
    public sealed class DrawnIcon : BorderBase
    {
        private readonly IconDrawing _drawing;
        private (double X, double Y, double Unit) _drawn;

        /// <param name="size">How wide and high it is, like a glyph's font size.</param>
        public DrawnIcon(IconDrawing drawing, double size = 16)
        {
            _drawing = drawing;
            Width = Height = size;
            IsHitTestVisible = false;
            // A mirrored card would turn the picture and its mirror image around.
            FlowDirection = FlowDirection.LeftToRight;
#if NET48 || WINDOWS
            SetBinding(BorderBrushProperty, new Binding { Path = new PropertyPath(System.Windows.Documents.TextElement.ForegroundProperty), RelativeSource = RelativeSource.Self });
#else
            this[!BorderBrushProperty] = this[!Avalonia.Controls.Documents.TextElement.ForegroundProperty];
#endif
            // It can come to stand elsewhere between two pixels without being laid out again.
            LayoutUpdated += (_, _) => { if (RenderSize.Width > 0 && !At().Equals(_drawn)) InvalidateVisual(); };
        }

        /// <summary>Where it starts on the screen, in pixels, and how many of them one of its units is.</summary>
        private (double X, double Y, double Unit) At()
        {
            Visual root = this;
            double slidX = 0, slidY = 0;
            while (true)
            {
                // A tile that slides to its place is drawn for where it comes to rest.
                if (root is FrameworkElement { RenderTransform: TranslateTransform slide }) { slidX += slide.X; slidY += slide.Y; }
                if (VisualTreeHelper.GetParent(root) is not Visual up) break;
                root = up;
            }
            double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
            GeneralTransform toRoot = TransformToVisual(root);
            Point corner = toRoot.Transform(new Point(0, 0)), across = toRoot.Transform(new Point(1, 0));
            double unit = Math.Abs(across.X - corner.X) * dpi;
            return (Math.Round(corner.X * dpi - slidX * unit, 3), Math.Round(corner.Y * dpi - slidY * unit, 3), Math.Round(unit, 5));
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            _drawn = At();
            var (x, y, pixels) = _drawn;
            double unit = pixels * Width / 16;   // a sixteenth of the icon, in the screen's pixels
            if (_drawing == IconDrawing.None || BorderBrush is not { } ink || !(unit > 0)) return;
            int Whole(double units) => Math.Max(1, (int)Math.Floor(units * unit + 0.501));
            // At 100% a half is 6 by 11 and stands 1 from the mirror, which is 1 thick and 2 longer than it at both ends.
            int line = Whole(1), gap = line, wide = Whole(6), high = Whole(11), over = Whole(2), box = Whole(16);
            int along = 2 * (wide + gap) + line, tall = high + 2 * over;
            double left = Math.Round(x) + (box - along) / 2, top = Math.Round(y) + (box - tall) / 2;
            bool down = _drawing == IconDrawing.FlipVertical;
            if (down) (left, top) = (Math.Round(x) + (box - tall) / 2, Math.Round(y) + (box - along) / 2);
            // Along is the way across the mirror. Turned on its side the whole picture is the other one.
            Point Px(double a, double b) => new((left + (down ? b : a) - x) / pixels, (top + (down ? a : b) - y) / pixels);

            // Tinted is a second part, for another color or for lines that overlap the first.
            StreamGeometry shape = new(), tinted = new();
            var layers = new List<StreamGeometry>();
            using (var others = tinted.Open())
            using (var figures = shape.Open())
            {
                var into = figures;
                void Figure(params Point[] corners)
                {
                    into.BeginFigure(corners[0], true, true);
                    foreach (var corner in corners.Skip(1)) into.LineTo(corner, false, false);
                }
                // A part of its own, for a drawing with many lines that cross. Inside one shape a crossing would be a hole.
                void Layer(Action draw)
                {
                    var layer = new StreamGeometry();
                    var before = into;
                    using (var own = layer.Open()) { into = own; draw(); }
                    into = before;
                    layers.Add(layer);
                }
                // A place in the icon's box, in pixels from its corner, and a rectangle there.
                Point At(double across, double under) => new((Math.Round(x) + across - x) / pixels, (Math.Round(y) + under - y) / pixels);
                void Block(double from, double under, double across, double tall) =>
                    Figure(At(from, under), At(from + across, under), At(from + across, under + tall), At(from, under + tall));
                if (_drawing == IconDrawing.GearClock)
                {
                    // The gear is the Settings glyph's, in units of a sixteenth. Its second figure is the hole that leaves the outline.
                    double middleX = Math.Round(x) + 8 * unit - x, middleY = Math.Round(y) + 8 * unit - y;
                    Point[] Teeth(double tip, double root, double tipHalf, double rootHalf) =>
                        [.. Enumerable.Range(0, 32).Select(i =>
                        {
                            bool atTip = i % 4 is 1 or 2;
                            double turn = (i / 4 * 45 + 22.5 + (atTip ? tipHalf : rootHalf) * (i % 4 < 2 ? -1 : 1)) * Math.PI / 180, far = (atTip ? tip : root) * unit;
                            return new Point((middleX + far * Math.Cos(turn)) / pixels, (middleY + far * Math.Sin(turn)) / pixels);
                        })];
                    Figure(Teeth(8.1, 5.94, 11.54, 19.8));
                    Figure(Teeth(7.12, 5.07, 7.1, 14.15));
                    // One hand up and one down to the right, as in the History icon. The upright one is on whole pixels.
                    double reach = 2.85 * unit, bend = 0.29 * line, side = Math.Sqrt(0.5) * line;
                    int axis = Whole(8);
                    Figure(At(axis - line, axis - Whole(4)), At(axis, axis - Whole(4)), At(axis, axis + bend), At(axis + reach, axis + bend + reach), At(axis + reach - side, axis + bend + reach + side),
                        At(axis - line, axis + bend + Math.Sqrt(2) * line - line));
                }
                else if (_drawing == IconDrawing.NumberedLines)
                {
                    // The numbers are made of squares as large as a line is thick, so they are sharp at every scale.
                    int second = Whole(8), from = Whole(6);
                    Figure(At(line, line), At(2 * line, line), At(2 * line, 5 * line), At(3 * line, 5 * line), At(3 * line, 6 * line), At(0, 6 * line),
                        At(0, 5 * line), At(line, 5 * line), At(line, 3 * line), At(0, 3 * line), At(0, 2 * line), At(line, 2 * line));
                    Block(from, 3 * line, box - from, line);
                    foreach (var (column, row, cells) in new[] { (0, 1, 2), (2, 2, 1), (1, 3, 1), (0, 4, 1), (0, 5, 3) }) Block(column * line, second + row * line, cells * line, line);
                    Block(from, second + 3 * line, box - from, line);
                }
                else if (_drawing == IconDrawing.ArcLine)
                {
                    int end = Whole(3), under = Whole(11), peak = Whole(3);
                    double half = box / 2.0, reach = half - (end - line) / 2;
                    Point Bow(double degrees, double thick) => At(half + (reach - thick) * Math.Cos(degrees * Math.PI / 180), under - (under - peak - thick) * Math.Sin(degrees * Math.PI / 180));
                    Figure([.. Enumerable.Range(0, 37).Select(i => Bow(i * 5, 0)), .. Enumerable.Range(0, 37).Select(i => Bow(180 - i * 5, line))]);
                    Block(0, under, end, end);
                    Block(box - end, under, end, end);
                }
                else if (_drawing == IconDrawing.UpsideDown)
                {
                    int side = Whole(2), bar = Whole(6);
                    double half = box / 2.0, high4 = 4 * unit, low = 11.6 * unit, tip = 10.1 * unit;
                    Block(side, 0, box - 2 * side, box);
                    Block(side + line, line, box - 2 * (side + line), box - 2 * line);
                    // The letter, with the hole above its bar. In is how far a leg's inner edge is from the middle at a height.
                    double In(double at) => 2.4 * unit * (tip - at) / (tip - high4);
                    Figure(At(half - 3.6 * unit, high4), At(half - In(high4), high4), At(half - In(bar), bar), At(half + In(bar), bar), At(half + In(high4), high4), At(half + 3.6 * unit, high4),
                        At(half + 0.6 * unit, low), At(half - 0.6 * unit, low));
                    Figure(At(half - In(bar + line), bar + line), At(half + In(bar + line), bar + line), At(half, tip));
                }
                else if (_drawing == IconDrawing.FitWidth)
                {
                    int end = Whole(3), head = Whole(3), from = 2 * line, half = box / 2;
                    Block(0, end, line, box - 2 * end);
                    Block(box - line, end, line, box - 2 * end);
                    Figure(At(from, half), At(from + head, half - head), At(from + head, half - line), At(box - from - head, half - line), At(box - from - head, half - head),
                        At(box - from, half), At(box - from - head, half + head), At(box - from - head, half + line), At(from + head, half + line), At(from + head, half + head));
                }
                else if (_drawing == IconDrawing.RecordDot)
                {
                    double half = box / 2.0;
                    void Circle(double far) => Figure([.. Enumerable.Range(0, 90).Select(i => At(half + far * Math.Cos(i * Math.PI / 45), half + far * Math.Sin(i * Math.PI / 45)))]);
                    Circle(half);
                    Circle(half - line);
                    into = others;
                    Circle(5 * unit);
                }
                else if (_drawing == IconDrawing.ShieldOff)
                {
                    // The outline is that of the Trust glyph, 15 wide, and the line goes from corner to corner of the box.
                    double wide15 = Whole(15), middle = wide15 / 2, across = wide15 / 15, root = Math.Sqrt(0.5) * line, clear = 3.2 * root;
                    // The right half as bends of three points, counted from the middle, so many pixels inside the outline.
                    List<(double X, double Y)> Half(int inside)
                    {
                        double x1 = inside / across, y1 = inside / unit;
                        (double X, double Y)[] p = [(0, y1), (1.5 - 0.4 * x1, y1), (2.8 - 0.58 * x1, 0.84 + 0.82 * y1), (4.7 - 0.6 * x1, 2 + 0.87 * y1), (7.5 - x1, 2 + 0.98 * y1),
                            (7.5 - x1, 4), (7.5 - x1, 6), (7.5 - x1, 11.6 - 0.7 * y1), (0, 16 - 1.18 * y1)];
                        return [.. from bend in new[] { 0, 2, 4, 6 } from i in Enumerable.Range(0, 12) let t = i / 12.0
                            select ((1 - t) * (1 - t) * p[bend].X + 2 * t * (1 - t) * p[bend + 1].X + t * t * p[bend + 2].X, (1 - t) * (1 - t) * p[bend].Y + 2 * t * (1 - t) * p[bend + 1].Y + t * t * p[bend + 2].Y), p[8]];
                    }
                    // What an outline has on one side of the line, clear of it, from end to end. Side is 1 for above it and -1 for below.
                    List<Point> Part(int inside, int side)
                    {
                        var half = Half(inside);
                        var all = half.Select(p => (X: middle + p.X * across, Y: p.Y * unit)).Concat(half.Skip(1).Take(half.Count - 2).Reverse().Select(p => (X: middle - p.X * across, Y: p.Y * unit))).ToList();
                        double Over((double X, double Y) p) => side * (p.X - p.Y) - clear;
                        List<Point> kept = [];
                        int start = Enumerable.Range(0, all.Count).First(i => Over(all[i]) < 0 && Over(all[(i + 1) % all.Count]) >= 0);
                        for (int i = start; i < start + all.Count; i++)
                        {
                            var (from, to) = (all[i % all.Count], all[(i + 1) % all.Count]);
                            double a = Over(from), b = Over(to);
                            if (a >= 0) kept.Add(At(from.X, from.Y));
                            if (a >= 0 != b >= 0) kept.Add(At(from.X + (to.X - from.X) * a / (a - b), from.Y + (to.Y - from.Y) * a / (a - b)));
                        }
                        return kept;
                    }
                    foreach (int side in new[] { 1, -1 }) Figure([.. Part(0, side), .. Enumerable.Reverse(Part(line, side))]);
                    double first = 0.5 * unit, last = 15.5 * unit;
                    Figure(At(first, first), At(first + root, first), At(last, last - root), At(last, last), At(last - root, last), At(first, first + root));
                }
                else if (_drawing == IconDrawing.Spelling)
                {
                    int wide4 = Whole(4), low = Whole(7), mean = Whole(2);
                    double ry = (low - mean) / 2.0, rx = wide4 / 2.0;
                    // A bowl from one angle to another, as thick as a stem.
                    void Bowl(int from, double begin, double end)
                    {
                        Point On(double turn, double thick) => At(from + rx + (rx - thick) * Math.Cos(turn * Math.PI / 180), mean + ry + (ry - thick) * Math.Sin(turn * Math.PI / 180));
                        Figure([.. Enumerable.Range(0, 37).Select(i => On(begin + (end - begin) * i / 36, 0)), .. Enumerable.Range(0, 37).Select(i => On(end + (begin - end) * i / 36, line))]);
                    }
                    Bowl(Whole(1), 0, 360);
                    Bowl(Whole(6), 0, 360);
                    Bowl(Whole(11), 45, 315);
                    double root = Math.Sqrt(0.5) * line, turnX = 7 * unit, turnY = 15.2 * unit, heel = 3.7 * unit, tip = 6.2 * unit;
                    Figure(At(turnX - heel, turnY - heel), At(turnX, turnY), At(turnX + tip, turnY - tip), At(turnX + tip - root, turnY - tip - root), At(turnX, turnY - 2 * root), At(turnX - heel + root, turnY - heel - root));
                    // The stems overlap the bowls, so they are a shape of their own.
                    into = others;
                    Block(Whole(1) + wide4 - line, mean, line, low - mean);
                    Block(Whole(6), 0, line, low);
                }
                else if (_drawing == IconDrawing.Plug)
                {
                    // Everything is counted from the cord, so both sides are the same at every scale.
                    int cord = Whole(7), prong = Whole(3), side = Whole(5), neck = Whole(4), bend = Whole(7), foot = Whole(12);
                    double centerX = cord + line / 2.0, far = side + line / 2.0;
                    // The body: straight sides under a flat top, round at the foot.
                    void Body(double inside) => Figure([At(centerX - far + inside, neck + inside), At(centerX + far - inside, neck + inside),
                        .. Enumerable.Range(0, 37).Select(i => i * Math.PI / 36).Select(turn => At(centerX + (far - inside) * Math.Cos(turn), bend + (foot + line - inside - bend) * Math.Sin(turn)))]);
                    Body(0);
                    Body(line);
                    Block(cord - prong, 0, line, neck);
                    Block(cord + prong, 0, line, neck);
                    into = others;
                    Block(cord, foot, line, box - foot);
                }
                else if (_drawing == IconDrawing.HideBar)
                {
                    int bar = Whole(1), foot = Whole(15), under = Whole(6), dash = Whole(2), corner = dash + line;
                    Block(0, under, box, foot - under);
                    Block(line, under + line, box - 2 * line, foot - under - 2 * line);
                    // The outer dashes go around the corner, and the inner two have the same room on every side.
                    int apart = (box - 2 * corner - 2 * dash) / 3;
                    foreach (int end in new[] { 0, box - line }) Block(end, bar, line, dash);
                    Block(line, bar, dash, line);
                    Block(box - corner, bar, dash, line);
                    Block(corner + apart, bar, dash, line);
                    Block(box - corner - apart - dash, bar, dash, line);
                }
                else if (_drawing == IconDrawing.EyeOff)
                {
                    // Part of a circle, as thick as a line inside its edge. Angles go clockwise from the right.
                    void Arc(double centerX, double centerY, double far, double begin, double end) => Layer(() =>
                    {
                        Point On(double turn, double r) => At(centerX * unit + r * Math.Cos(turn * Math.PI / 180), centerY * unit + r * Math.Sin(turn * Math.PI / 180));
                        Figure([.. Enumerable.Range(0, 73).Select(i => On(begin + (end - begin) * i / 72, far * unit)), .. Enumerable.Range(0, 73).Select(i => On(end + (begin - end) * i / 72, far * unit - line))]);
                    });
                    double lid = Math.Asin(0.8) * 180 / Math.PI;
                    Arc(8, 14, 10, 270 - lid, 270 + lid);
                    Arc(8, 2, 10, 90, 90 + lid);
                    Arc(8, 8, 4, 90, 365);
                    Layer(() => Figure([.. Enumerable.Range(0, 36).Select(i => i * Math.PI / 18).Select(turn => At((8 + Math.Cos(turn)) * unit, (8 + Math.Sin(turn)) * unit))]));
                    // The sign for no. Its line ends inside the ring.
                    Arc(12.5, 12.5, 3.5, 0, 360);
                    double root = Math.Sqrt(0.5) * line / 2, reach = 3 * Math.Sqrt(0.5) * unit, middle = 12.5 * unit;
                    Layer(() => Figure(At(middle - reach + root, middle - reach - root), At(middle + reach + root, middle + reach - root), At(middle + reach - root, middle + reach + root), At(middle - reach - root, middle - reach + root)));
                }
                else if (_drawing == IconDrawing.MoveArrows)
                {
                    // One arrow, turned three times around the middle of its shaft.
                    int shaft = Whole(7), far = 2 * shaft + line, foot = Whole(5);
                    double root = Math.Sqrt(0.5) * line, arm = 2.8 * unit;
                    foreach (var turn in new Func<double, double, Point>[] { (a, b) => At(a, b), (a, b) => At(a, far - b), (a, b) => At(b, a), (a, b) => At(far - b, a) })
                    {
                        double middle = far / 2.0;
                        Layer(() => Figure(turn(middle, 0), turn(middle + arm, arm), turn(middle + arm - root, arm + root), turn(middle, 2 * root), turn(middle - arm + root, arm + root), turn(middle - arm, arm)));
                        Layer(() => Figure(turn(shaft, line), turn(shaft + line, line), turn(shaft + line, foot), turn(shaft, foot)));
                    }
                }
                else if (_drawing == IconDrawing.ResizeArrow)
                {
                    int near = Whole(2), tip = box - near, head = Whole(5);
                    double half = Math.Sqrt(0.5) * line, inset = near + line / 2.0;
                    Layer(() => Block(near, tip - line, head, line));
                    Layer(() => Block(near, tip - head, line, head));
                    Layer(() => Block(tip - head, near, head, line));
                    Layer(() => Block(tip - line, near, line, head));
                    Layer(() => Figure(At(inset, box - inset - half), At(box - inset - half, inset), At(box - inset, inset + half), At(inset + half, box - inset)));
                }
                else if (_drawing == IconDrawing.FourCorners)
                {
                    int near = Whole(1), tip = box - near, arm = Whole(4);
                    foreach (int column in new[] { near, tip - line })
                        foreach (int row in new[] { near, tip - line })
                        {
                            Layer(() => Block(column == near ? near : tip - arm, row, arm, line));
                            Layer(() => Block(column, row == near ? near : tip - arm, line, arm));
                        }
                }
                else if (_drawing is >= IconDrawing.AlignLeft and <= IconDrawing.FitSize)
                {
                    foreach (var (column, row, across, tall2) in Arranged(_drawing, box, line)) Block(column, row, across, tall2);
                }
                else if (_drawing == IconDrawing.ZippedFolder && box < 16)
                {
                    // Too few pixels for a pull and a tab: they would fill, and the folder would be darker than the icons beside it.
                    int edge = Whole(2), end = Whole(13), teeth = Whole(5.5);
                    Block(edge, 0, end - edge + line, line);
                    Block(edge, line, line, box - 2 * line);
                    Block(end, line, line, box - 2 * line);
                    Block(edge, box - line, end - edge + line, line);
                    for (int n = 0; (n + 2) * line <= box - line; n++) Block(teeth + n % 2 * line, (n + 1) * line, line, line);
                }
                else if (_drawing == IconDrawing.ZippedFolder)
                {
                    int left2 = Whole(2), tab = Whole(12), right = Whole(15), hang = Whole(5), wall = tab + (right - tab - line) / 2, teeth = Whole(5), pull = Whole(4);
                    Block(left2, 0, right - left2, line);
                    Block(left2, line, line, box - 2 * line);
                    Block(left2, box - line, wall + line - left2, line);
                    // The folder's tab at its upper right, and the wall below it.
                    Block(tab, line, line, hang - line);
                    Block(right - line, line, line, hang - line);
                    Block(tab, hang, right - tab, line);
                    Block(wall, hang + line, line, box - hang - 2 * line);
                    // The zipper: its pull, and teeth that take turns.
                    int across = 2 * (teeth - pull) + 2 * line;
                    Block(pull, line, line, hang - 2 * line);
                    Block(pull + across - line, line, line, hang - 2 * line);
                    Block(pull, hang - line, across, line);
                    for (int n = 0; hang + (n + 1) * line <= box - line; n++) Block(teeth + n % 2 * line, hang + n * line, line, line);
                }
                else if (_drawing == IconDrawing.Strikethrough)
                {
                    int foot = Whole(14), stem = Whole(8), end = Whole(7), struck = Whole(9), mean = Whole(5);
                    void Bowl(double from, double to, double head, double bottom, double begin, double finish) => Layer(() =>
                    {
                        double rx = (to - from) / 2, ry = (bottom - head) / 2;
                        Point On(double turn, double thick) => At(from + rx + (rx - thick) * Math.Cos(turn * Math.PI / 180), head + ry + (ry - thick) * Math.Sin(turn * Math.PI / 180));
                        Figure([.. Enumerable.Range(0, 73).Select(i => On(begin + (finish - begin) * i / 72, 0)), .. Enumerable.Range(0, 73).Select(i => On(finish + (begin - finish) * i / 72, line))]);
                    });
                    // The a: a hook over a bowl that hangs from the line. The b: a stem and a bowl.
                    Bowl(Whole(1), end, mean, mean + 6 * unit, 205, 360);
                    Bowl(0.6 * unit, end, struck, foot, 0, 360);
                    Layer(() => Block(end - line, mean + Whole(2), line, foot - mean - Whole(2)));
                    Bowl(stem, box, mean, foot, 0, 360);
                    Layer(() => Block(stem, Whole(1), line, foot - Whole(1)));
                    Layer(() => Block(0, struck, box, line));
                }
                else if (_drawing is IconDrawing.Groups or IconDrawing.GroupsEdit)
                {
                    // The edges of two notes behind a third, which has writing on it. For the pencil the note stops short at its lower right.
                    bool edit = _drawing == IconDrawing.GroupsEdit;
                    int near = Whole(7), head = Whole(5), foot = Whole(15), rest = foot - head;
                    if (!edit)
                    {
                        Block(0, head, box, rest);
                        Block(line, head + line, box - 2 * line, rest - 2 * line);
                    }
                    else
                    {
                        Block(0, head, box, line);
                        Block(0, head + line, line, rest - line);
                        Block(line, foot - line, near - line, line);
                        Block(box - line, head + line, line, line);
                    }
                    Block(Whole(1), head - 2 * line, box - 2 * Whole(1), line);
                    Block(Whole(3), head - 4 * line, box - 2 * Whole(3), line);
                    int free = (rest - 4 * line) / 3;   // above, between and below the two lines of writing
                    Block(Whole(3), head + line + free, edit ? Whole(5) : box - 2 * Whole(3), line);
                    Block(Whole(3), foot - 2 * line - free, edit ? Whole(3) : Whole(6), line);
                    if (edit)
                    {
                        into = others;
                        double half = 1.35 * unit * Math.Sqrt(0.5);
                        Point Pen(double across, double under, int side) => At(across * unit + side * half, under * unit + side * half);
                        Figure(Pen(15, 8, -1), Pen(15, 8, 1), Pen(10.2, 12.8, 1), At(8.2 * unit, 14.8 * unit), Pen(10.2, 12.8, -1));
                    }
                }
                else if (_drawing == IconDrawing.LineNumbers)
                {
                    // The numbers of the numbered list, a line down the page, and text of four lengths.
                    int second = Whole(8), gutter = Whole(5), from = Whole(8);
                    Figure(At(line, line), At(2 * line, line), At(2 * line, 5 * line), At(3 * line, 5 * line), At(3 * line, 6 * line), At(0, 6 * line),
                        At(0, 5 * line), At(line, 5 * line), At(line, 3 * line), At(0, 3 * line), At(0, 2 * line), At(line, 2 * line));
                    foreach (var (column, row, cells) in new[] { (0, 1, 2), (2, 2, 1), (1, 3, 1), (0, 4, 1), (0, 5, 3) }) Block(column * line, second + row * line, cells * line, line);
                    Block(gutter, 0, line, box);
                    foreach (var (under, shorter) in new[] { (2, 0), (5, 3), (10, 1), (13, 4) }) Block(from, Whole(under), box - from - (shorter == 0 ? 0 : Whole(shorter)), line);
                }
                else if (_drawing == IconDrawing.CopyLink)
                {
                    // The Copy glyph's two pages. The chain covers the lower part of the front one, and at 16 pixels or fewer there is none.
                    bool chained = box > 16;
                    // So many lines would be darker than the glyphs beside it if one and a half pixels became two.
                    line = gap = Math.Max(1, (int)Math.Floor(unit + 0.49));
                    int back = Whole(1), page = Whole(5), head = Whole(3), end = Whole(15), backFoot = Whole(13);
                    int chain = box - Whole(10), deep = 2 * Whole(2.5) + line, chainTop = box - deep, stop = chained ? chainTop - gap : box, backEnd = chained ? Math.Min(page, chain - gap) : page;
                    int wider = line > unit ? 1 : 0, fold = Whole(4) + wider;   // where a line is rounded up the folded corner would fill
                    double slant = Math.Sqrt(2) * line, cut = 7.71 * unit - wider, corner = end - 3.29 * unit - wider;
                    Figure(At(back, 0), At(cut, 0), At(cut + head, head), At(cut + head - slant, head), At(cut + line - slant, line), At(back + line, line),
                        At(back + line, backFoot - line), At(backEnd, backFoot - line), At(backEnd, backFoot), At(back, backFoot));
                    Figure(At(page, head), At(corner, head), At(end, head + end - corner), At(end, stop), At(end - line, stop), At(end - line, head + end - line - corner + slant),
                        At(corner + line - slant, head + line), At(page + line, head + line), At(page + line, stop), At(page, stop));
                    Layer(() => Block(end - fold, head + line, line, fold - line));
                    Layer(() => Block(end - fold, head + fold - line, fold, line));
                    if (!chained) Block(page + line, box - line, end - page - 2 * line, line);
                    else
                    {
                        // Two links with round ends, open toward each other, and the bar that joins them.
                        double round = deep / 2.0, middle = chainTop + round;
                        int half = (box - chain - line) / 2;
                        void Link(double edge, int way)
                        {
                            Point Bow(double turn, double far) => At(edge + way * (round - far * Math.Cos(turn)), middle + far * Math.Sin(turn));
                            double Turn(int i) => (i / 12.0 - 1) * Math.PI / 2;
                            Figure([At(edge + way * half, chainTop), .. Enumerable.Range(0, 25).Select(i => Bow(Turn(i), round)), At(edge + way * half, box), At(edge + way * half, box - line),
                                .. Enumerable.Range(0, 25).Select(i => Bow(Turn(24 - i), round - line)), At(edge + way * half, chainTop + line)]);
                        }
                        Link(chain, 1);
                        Link(box, -1);
                        Block(chain + 2 * line, chainTop + (deep - line) / 2, box - chain - 4 * line, line);
                    }
                }
                else if (_drawing == IconDrawing.MapBlocks)
                {
                    int edge = Whole(1), foot = box - edge, wall = Whole(8), floor = Whole(7), inset = 2 * line;
                    Block(0, edge, box, foot - edge);
                    Block(line, edge + line, wall - line, foot - edge - 2 * line);
                    Block(wall + line, edge + line, box - wall - 2 * line, floor - edge - line);
                    Block(wall + line, floor + line, box - wall - 2 * line, foot - floor - 2 * line);
                    // Each block has as much room around it as a line is thick.
                    Block(inset, edge + inset, wall - inset - line, foot - edge - 2 * inset);
                    into = others;
                    Block(wall + inset, edge + inset, box - wall - 2 * inset, floor - edge - inset - line);
                }
                else
                {
                    double mirror = wide + gap, image = mirror + line + gap, foot = over + high;
                    Figure(Px(mirror, 0), Px(mirror + line, 0), Px(mirror + line, tall), Px(mirror, tall));
                    Figure(Px(wide, over), Px(wide, foot), Px(0, foot));
                    Figure(Px(image, over), Px(image, foot), Px(image + wide, foot));
                    // The outline is as thick on its slope as on its side and its foot. Inside another figure this one is a hole.
                    double slope = Math.Sqrt(wide * wide + high * high) * line;
                    Figure(Px(image + line, over + (high * line + slope) / wide), Px(image + line, foot - line), Px(image + (wide * (high - line) - slope) / high, foot - line));
                }
            }
#if NET48 || WINDOWS
            // The edges are on whole pixels already, and WPF's own rounding would move them.
            drawingContext.PushGuidelineSet(NoGuides);
#endif
            drawingContext.DrawGeometry(ink, null, shape);
            foreach (var layer in layers) drawingContext.DrawGeometry(ink, null, layer);
            if (_drawing == IconDrawing.RecordDot)
            {
                // Where words are pale the ground is dark, so the red is a bright one. White on a dark hover color is pale too.
                bool pale = Pale(TryFindResource("TextBrush")) || Pale(ink);
                drawingContext.DrawGeometry(new SolidColorBrush(pale ? Color.FromRgb(0xFF, 0x3B, 0x30) : Color.FromRgb(0xD4, 0, 0)), null, tinted);
            }
            else if (_drawing is IconDrawing.Spelling or IconDrawing.Plug or IconDrawing.GroupsEdit) drawingContext.DrawGeometry(ink, null, tinted);
            else if (_drawing == IconDrawing.MapBlocks)
            {
                drawingContext.PushOpacity(0.43);
                drawingContext.DrawGeometry(ink, null, tinted);
                drawingContext.Pop();
            }
#if NET48 || WINDOWS
            drawingContext.Pop();
#endif
        }

        /// <summary>The rectangles of an arranging icon, in whole pixels of its box, none over another. Each is worked out lying on its
        /// side or standing, whichever is simpler, and turned at the end.</summary>
        private static IEnumerable<(int X, int Y, int Width, int Height)> Arranged(IconDrawing drawing, int box, int line)
        {
            // The picture is a line smaller than the box, so that a line can stand in its very middle.
            int size = Math.Max(1, box - line - box % 2), center = (size - line) / 2;
            int Near(double pixels) => (int)Math.Floor(pixels + 0.501);
            // A part of the size that leaves as much on one side as on the other.
            int Part(double part) => size - 2 * Near(size * (1 - part) / 2);
            var ink = new bool[size, size];
            void Fill(int x, int y, int wide, int high)
            {
                for (int down = Math.Max(0, y); down < Math.Min(size, y + high); down++)
                    for (int across = Math.Max(0, x); across < Math.Min(size, x + wide); across++) ink[down, across] = true;
            }
            void Outline(int x, int y, int wide, int high)
            {
                Fill(x, y, wide, line);
                Fill(x, y + high - line, wide, line);
                Fill(x, y, line, high);
                Fill(x + wide - line, y, line, high);
            }
            bool turned = drawing is IconDrawing.AlignTop or IconDrawing.AlignMiddle or IconDrawing.AlignBottom or IconDrawing.SameWidth or IconDrawing.FitHeight or IconDrawing.SpreadDown
                or IconDrawing.MoreSpaceDown or IconDrawing.LessSpaceDown;
            int bar = Near(box * 0.2), tall = Part(0.72), top = (size - tall) / 2;
            if (drawing <= IconDrawing.AlignBottom)
            {
                int side = (drawing - IconDrawing.AlignLeft) % 3, first = (size - 2 * bar) / 3, room = size - 2 * line;
                Fill(side * center, 0, line, size);
                void Bar(int y, int length) => Fill(side == 0 ? 2 * line : side == 1 ? (size - length) / 2 : room - length, y, length, bar);
                // Standing, the short one comes first.
                Bar(first, turned ? Part(0.47) : room);
                Bar(size - first - bar, turned ? room : Part(0.47));
            }
            else if (drawing is IconDrawing.SameHeight or IconDrawing.SameWidth)
            {
                int apart = Math.Max(2, Near(box * 0.1)), more = 2 * Math.Max(1, box / 16), second = Math.Max(bar, 2 * line + 1);
                int measure = Math.Max(line, size - 2 * second - more - 2 * apart), from = size - measure;
                Outline(0, top, second + more, tall);
                Outline(second + more + apart, top, second, tall);
                Fill(from, top, measure, line);
                Fill(from, top + tall - line, measure, line);
                Fill(from + (measure - line) / 2, top, line, tall);
            }
            else if (drawing is IconDrawing.SpreadAcross or IconDrawing.SpreadDown)
            {
                int post = Part(0.82), high = Part(0.47), apart = Math.Max(1, (center - 3 * line - 2) / 2);
                foreach (int x in new[] { 0, center, size - line }) Fill(x, (size - post) / 2, line, post);
                foreach (int x in new[] { line + apart, center + line + apart }) Outline(x, (size - high) / 2, center - line - 2 * apart, high);
            }
            else if (drawing == IconDrawing.SameSize)
            {
                int wide = (size - line - 2) / 2, high = Part(0.6);
                Outline(0, (size - high) / 2, wide, high);
                Outline(size - wide, (size - high) / 2, wide, high);
            }
            else if (drawing == IconDrawing.FitSize)
            {
                int begin = 2 * line, end = size - begin, head = Near(box * 0.22);
                Outline(0, 0, size, size);
                Fill(begin, begin, head, line);
                Fill(begin, begin, line, head);
                Fill(end - head, end - line, head, line);
                Fill(end - line, end - head, line, head);
                for (int step = begin; step <= end - line; step++) Fill(step, step, line, line);
            }
            else if (drawing is IconDrawing.LessSpaceAcross or IconDrawing.LessSpaceDown)
            {
                int right = center + line + 1, left = center - line - 1;
                Fill(center, top, line, tall);
                Fill(0, center, center - 1, line);
                Fill(right, center, center - 1, line);
                for (int step = 0; step < Near(box * 0.25); step++)
                    foreach (int y in new[] { center - step, center + step })
                    {
                        Fill(left - step, y, line, line);
                        Fill(right + step, y, line, line);
                    }
            }
            else
            {
                int tip = line + 1, reach = size - 2 * tip, head = Near(box * 0.25), shaft = (reach - line - 2) / 2;
                if (drawing == IconDrawing.FitHeight) (head, shaft) = (Math.Min(head, reach / 3), reach);
                Fill(0, top, line, tall);
                Fill(size - line, top, line, tall);
                Fill(tip, center, shaft, line);
                Fill(size - tip - shaft, center, shaft, line);
                // The heads are steps of a line's thickness.
                for (int step = 0; step < head; step++)
                    foreach (int y in new[] { center - step, center + step })
                    {
                        Fill(tip + step, y, line, line);
                        Fill(size - tip - line - step, y, line, line);
                    }
            }
            // Rows that are alike become one row of rectangles.
            bool At(int x, int y) => turned ? ink[x, y] : ink[y, x];
            int margin = (box - size) / 2;
            for (int y = 0, next; y < size; y = next)
            {
                for (next = y + 1; next < size && Enumerable.Range(0, size).All(x => At(x, next) == At(x, y)); next++) { }
                for (int x = 0; x < size; x++)
                {
                    int begin = x;
                    while (x < size && At(x, y)) x++;
                    if (x > begin) yield return (margin + begin, margin + y, x - begin, next - y);
                }
            }
        }

        private static bool Pale(object? brush) => brush is SolidColorBrush { Color: var c } && 0.299 * c.R + 0.587 * c.G + 0.114 * c.B > 150;

#if NET48 || WINDOWS
        private static readonly GuidelineSet NoGuides = (GuidelineSet)new GuidelineSet().GetAsFrozen();
#endif
    }

    /// <summary>
    /// A DrawnIcon that can be written in XAML: &lt;kit:DrawnIconHolder Drawing="EyeOff" Size="14"/&gt;. It has the color of the
    /// text around it, and no margin or alignment of its own, so a style can give it the place of the glyphs beside it.
    /// </summary>
    public sealed class DrawnIconHolder : Decorator
    {
        public static readonly DependencyProperty DrawingProperty = DependencyProperty.Register(
            nameof(Drawing), typeof(IconDrawing), typeof(DrawnIconHolder), new PropertyMetadata(IconDrawing.None, (on, _) => ((DrawnIconHolder)on).Fill()));

        /// <summary>How wide and high the icon is, like a glyph's font size.</summary>
        public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(
            nameof(Size), typeof(double), typeof(DrawnIconHolder), new PropertyMetadata(16.0, (on, _) => ((DrawnIconHolder)on).Fill()));

        public IconDrawing Drawing
        {
            get => (IconDrawing)GetValue(DrawingProperty)!;
            set => SetValue(DrawingProperty, value);
        }

        public double Size
        {
            get => (double)GetValue(SizeProperty)!;
            set => SetValue(SizeProperty, value);
        }

        private void Fill() => Child = Drawing == IconDrawing.None ? null : new DrawnIcon(Drawing, Size);
    }

    /// <summary>
    /// Makes a card's tile grid customizable. A small pencil in the card's top-right corner turns
    /// on edit mode: the card stays open with an accent border, a Hidden drawer two tiles wide slides out on the right,
    /// and tiles move by dragging: a tile under the pointer shows an open hand, the hand closes as the tile is picked
    /// up, the tile follows the pointer, and the other tiles slide aside to show where it will land, on the card in any
    /// spot or in the drawer. A click without a drag moves a tile to the other side, which also works from the
    /// keyboard. The card's tiles flow in the user's order with no gaps; taking one away slides the rest up.
    /// Locked tiles, the card's most important actions, can't be hidden or dragged and are drawn dimmed. The drawer's
    /// close X ends editing, and Reset to default returns to the starting layout. Only big cards get this; a small
    /// card stays fixed.
    /// DefaultHidden names the tiles that start in the drawer (an action that rarely belongs on that card, like Paste
    /// on a picture, or a spare the app offers); the user can drag them out, and Reset to default returns to exactly
    /// this set.
    /// Load and Save carry the user's layout in the app's own settings: "v2:", the card's tile ids in order joined by
    /// "|", then "/" and the drawer's tile ids, once the user has changed anything, and null (store it as empty) for
    /// the defaults. A "v1:" layout (the hidden tile ids alone) still loads.
    /// </summary>
    public sealed class CardEdit
    {
        public CardEdit(Func<string?> load, Action<string?> save) { Load = load; Save = save; }
        public Func<string?> Load { get; }
        public Action<string?> Save { get; }
        public Func<CardTile, bool> Locked { get; init; } = _ => false;
        public Func<CardTile, bool> DefaultHidden { get; init; } = _ => false;
        /// <summary>Tells apart two customizable grids on one card (KillerPDF #496: the page card's top box and its tools).
        /// Only one of them edits at a time: its pencil ends editing on the other first.</summary>
        public string Key { get; init; } = "";
        public string EditTip { get; init; } = "Customize this card";
        public string DoneTip { get; init; } = "Done";
        public string ResetTip { get; init; } = "Reset to default";
        /// <summary>The drawer's Reset link text: a word, because a circular arrow reads as Refresh.</summary>
        public string ResetLabel { get; init; } = "Reset";
        public string HiddenLabel { get; init; } = "Hidden";
        public string HiddenHint { get; init; } = "Drag a tile here to hide it";
        public string LockedTip { get; init; } = "Always shown";
        /// <summary>What a screen reader hears after Alt+arrow moves a tile: {0} the tile, {1} its place, {2} how many.</summary>
        public string MovedText { get; init; } = "{0}, position {1} of {2}";
    }

    /// <summary>
    /// Builds card-menu rows in code, for the menus that are made at open time rather than in
    /// XAML (KillerNotes 1.7.0: the graph, sketch pad, dictation and Tags dialog cards). Every
    /// row is a MenuItem on the kit's card styles (CardSlot, CardQuickButton, CardToggle,
    /// CardSegment, CardLabel in Controls.xaml), so a card built here and one written in XAML
    /// look and behave the same. Ordinary MenuItems still go in as they are, after a Separator,
    /// for the short list at the bottom of a card.
    ///
    /// A control closes its card before it runs its action, the way a menu row does, so a
    /// dialog the action opens never sits under a card that is still open.
    /// </summary>
    public static class CardBuilder
    {
        /// <summary>"Name (Ctrl+X)", or the name alone when there is no shortcut.</summary>
        public static string Tip(string name, string? gesture) =>
            string.IsNullOrEmpty(gesture) ? name : name + " (" + gesture + ")";

        /// <summary>A ContextMenu on the CardMenu style. width is the card's own width; the
        /// template's 22px shadow halo on each side is added here.</summary>
        public static ContextMenu Menu(double width = 360)
        {
            var menu = new ContextMenu();
            menu.SetResourceReference(FrameworkElement.StyleProperty, "CardMenu");
            menu.MinWidth = width + 44;
            menu.MaxWidth = width + 44;
            return menu;
        }

        /// <summary>
        /// Set once at startup by an app that has TabTitleScroll, as
        /// <c>CardBuilder.LineScroll = clip =&gt; { TabTitleScroll.SetHoverSource(clip, clip); TabTitleScroll.PlayWhenShown(clip); };</c>.
        /// Header lines then fade at the card's edge, scroll to their end once a second after the card opens, and
        /// scroll again under the pointer, as a tab title does. This file is
        /// copied unchanged into every app and TabTitleScroll takes each app's namespace, so the kit cannot name
        /// it; without the hook a long line ends in an ellipsis.
        /// </summary>
        public static Action<Border>? LineScroll { get; set; }

        /// <summary>
        /// The card's header: an optional icon at the left, the title, up to two dim lines under it, and a
        /// divider between it and the tiles. The divider is left off when the header ends the
        /// card or a quick strip, which rules itself, comes next. <paramref name="actions"/> docks at the right
        /// end, for an app's header button such as Delete.
        /// </summary>
        public static MenuItem Header(string title, string? meta = null, FrameworkElement? icon = null,
            string? detail = null, FrameworkElement? actions = null)
        {
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(HeaderLine(title, 14, FontWeights.SemiBold, "TextBrush", 0));
            if (!string.IsNullOrEmpty(meta)) text.Children.Add(HeaderLine(meta!, 11, FontWeights.Normal, "DimTextBrush", 1));
            if (!string.IsNullOrEmpty(detail)) text.Children.Add(HeaderLine(detail!, 11, FontWeights.Normal, "DimTextBrush", 1));
            var dock = new DockPanel { LastChildFill = true };
            if (actions != null)
            {
                DockPanel.SetDock(actions, Dock.Right);
                dock.Children.Add(actions);
            }
            if (icon != null)
            {
                var own = icon.Margin;
                icon.Margin = new Thickness(own.Left, own.Top, own.Right + 10, own.Bottom);
                icon.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(icon, Dock.Left);
                dock.Children.Add(icon);
            }
            dock.Children.Add(text);
            var rule = Rule("MenuSeparatorBrush", new Thickness(0, 6, 0, 2));
            var body = new StackPanel();
            body.Children.Add(dock);
            body.Children.Add(rule);
            var slot = Slot(body, new Thickness(4, 2, 4, 2));
            AutomationProperties.SetName(slot, title);
            slot.Loaded += (_, _) =>
            {
                bool bare = EndsCard(slot) || NextItem(slot) is MenuItem next && next.GetValue(RuledAboveProperty) is true;
                rule.Visibility = bare ? Visibility.Collapsed : Visibility.Visible;
                slot.Padding = new Thickness(4, 2, 4, bare ? 6 : 2);
            };
            return slot;
        }

        /// <summary>
        /// One header line at its full length inside a clip, so with LineScroll set a long one fades at the
        /// card's edge and scrolls to its end under the pointer; without it the line ends in an ellipsis.
        /// </summary>
        public static FrameworkElement HeaderLine(string value, double size, FontWeight weight, string brushKey, double top)
        {
            var line = new TextBlock { Text = value, FontSize = size, FontWeight = weight };
            line.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
            if (LineScroll is not { } scroll)
            {
                line.TextTrimming = TextTrimming.CharacterEllipsis;
                line.Margin = new Thickness(0, top, 0, 0);
                return line;
            }
            var run = new StackPanel { Orientation = Orientation.Horizontal };
            run.Children.Add(line);
            var clip = new Border { ClipToBounds = true, Child = run, Margin = new Thickness(0, top, 0, 0), Background = Brushes.Transparent };
            scroll(clip);
            return clip;
        }

        /// <summary>A header icon: an MDL2 glyph in a 32px box, in the color behind <paramref name="brushKey"/>.</summary>
        public static FrameworkElement HeaderGlyph(string glyph, string brushKey)
        {
            var mark = new TextBlock
            {
                Text = glyph, FontSize = 24, Width = 32, Height = 32, TextAlignment = TextAlignment.Center,
                LineHeight = 32, LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
            };
            mark.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
            return mark;
        }

        /// <summary>
        /// The mask every card divider and menu separator draws through: it fades the line out over its first
        /// and last 15%, so a divider never stops hard at the card's edge. Controls.xaml's
        /// Separator style uses it too.
        /// </summary>
        public static readonly Brush DividerFade = MakeDividerFade();

        private static Brush MakeDividerFade()
        {
            var fade = new LinearGradientBrush { StartPoint = KillerPDF.Services.GradientPoint.At(0, 0), EndPoint = KillerPDF.Services.GradientPoint.At(1, 0) };
            fade.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0));
            fade.GradientStops.Add(new GradientStop(Colors.Black, 0.15));
            fade.GradientStops.Add(new GradientStop(Colors.Black, 0.85));
            fade.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 1));
            fade.Freeze();
            return fade;
        }

        /// <summary>A 1px card divider in the color behind <paramref name="brushKey"/>, faded at both ends.</summary>
        public static Border Rule(string brushKey, Thickness margin)
        {
            var rule = new Border { Height = 1, Margin = margin, SnapsToDevicePixels = true, OpacityMask = DividerFade };
            rule.SetResourceReference(Border.BackgroundProperty, brushKey);
            return rule;
        }

        // A row that draws its own rule above it (the quick strip), so the header over it leaves its divider off.
        private static readonly DependencyProperty RuledAboveProperty = DependencyProperty.RegisterAttached(
            "RuledAbove", typeof(bool), typeof(CardBuilder), new PropertyMetadata(false));

        private static object? NextItem(MenuItem item)
        {
            if (ItemsControl.ItemsControlFromItemContainer(item) is not { } owner) owner = item.Parent as ItemsControl;
            if (owner == null) return null;
            int index = owner.Items.IndexOf(item);
            return index >= 0 && index + 1 < owner.Items.Count ? owner.Items[index + 1] : null;
        }

        /// <summary>The strip of quick buttons, ruled above and below like the note card's.</summary>
        public static MenuItem QuickStrip(string name, IEnumerable<CardAction> actions)
        {
            var grid = new UniformGrid { Rows = 1 };
            foreach (var a in actions)
            {
                var b = new Button { Content = a.Glyph, Tag = a.Caption, IsEnabled = a.Enabled, ToolTip = Tip(a.Tip, a.Gesture) };
                b.SetResourceReference(FrameworkElement.StyleProperty, "CardQuickButton");
                AutomationProperties.SetName(b, a.Tip);
                ToolTipService.SetShowOnDisabled(b, true);
                if (!string.IsNullOrEmpty(a.Gesture)) AutomationProperties.SetAcceleratorKey(b, a.Gesture);
                var run = a.Run;
                b.Click += (_, _) => { Close(b); run(); };
                if (a.Drawing != IconDrawing.None) ShowDrawing(b, a.Drawing);
                grid.Children.Add(b);
            }
            // No inset: with the card's 7px padding and border, a tile's hover sits 8px from the edge (family rule).
            grid.Margin = new Thickness(0, 4, 0, 4);
            var above = Rule("MenuBorderBrush", new Thickness(0));
            var below = Rule("MenuBorderBrush", new Thickness(0));
            var rule = new StackPanel();
            rule.Children.Add(above);
            rule.Children.Add(grid);
            rule.Children.Add(below);
            var slot = Slot(rule);
            slot.Padding = new Thickness(0);
            slot.SetValue(RuledAboveProperty, true);
            AutomationProperties.SetName(slot, name);
            // The rule below only separates the strip from rows under it; a card that ends at the
            // strip drew a stray line at its bottom edge.
            slot.Loaded += (_, _) => below.Visibility = EndsCard(slot) ? Visibility.Collapsed : Visibility.Visible;
            return slot;
        }

        /// <summary>A card row that holds controls rather than being a command (CardSlot), with its own padding.</summary>
        public static MenuItem Slot(object content, Thickness padding)
        {
            var slot = Slot(content);
            slot.Padding = padding;
            return slot;
        }

        /// <summary>
        /// The family tile strip: tiles in one row, or wrapped into rows of columns when there are more. A tile closes
        /// its card, then acts. Each tile fills its cell, so with the card's 7px padding and 1px edge its hover sits
        /// 8px from the card's edge (family rule). Put the result in a card with Slot(strip, new Thickness(0)).
        /// </summary>
        public static Border TileStrip(ContextMenu card, string name, int columns, IEnumerable<CardTile> tiles)
        {
            var list = tiles.Cast<CardTile?>().ToList();
            var grid = columns > 0 && list.Count > columns ? new UniformGrid { Columns = columns } : new UniformGrid { Rows = 1 };
            return Strip(card, name, grid, list);
        }

        /// <summary>The family card width in tiles: three across, the page cards' width.</summary>
        public const int CardColumns = 3;

        /// <summary>
        /// The family card grid. Its rules, which this method enforces so apps don't relearn them:
        /// 1. Aim for three tiles across (CardColumns), so every card is the page cards' width. A long caption wraps
        ///    inside its tile; it never widens the card, unless one word is wider than a caption
        ///    (FitLongestWord). The other exception: a fixed card of exactly
        ///    four tiles that would leave a tile alone on a row is one row of four instead, wider by one tile, since a
        ///    lone tile with two empty spots beside it looks wrong. A fixed card of one or two tiles is only as wide as
        ///    its tiles, so no card has empty cells beside a short first row.
        /// 2. Related tiles are one group and share a row: Copy, Cut and Paste; the turns; Save and Replace; Raise and
        ///    Lower. A group never shares a row with another group, and a group longer than a row continues on the
        ///    next row. Two or more tiles on an unfilled row share its whole width, and one alone sits in the middle, so
        ///    no row ends in a blank tile and none borrows a tile from the next group.
        /// 3. Groups run most used first: the clipboard row leads, a destructive tile (Clear) goes last, and Delete on
        ///    a card for one thing sits in the header, not in the grid.
        /// 4. A tile that only sometimes applies keeps its spot dimmed (Paste with nothing to paste), so the rows
        ///    don't shift under the pointer from one right-click to the next.
        /// 5. Cards carry no text rows; everything a card does is a tile or a flyout tile.
        /// Empty groups are skipped.
        /// </summary>
        public static Border TileGroups(ContextMenu card, string name, IEnumerable<IEnumerable<CardTile>> groups, int columns = CardColumns)
            => TileGroups(card, name, groups, null, columns);

        /// <summary>TileGroups with edit mode (CardEdit) when edit is set; see CardEdit for how it behaves.</summary>
        public static Border TileGroups(ContextMenu card, string name, IEnumerable<IEnumerable<CardTile>> groups, CardEdit? edit, int columns = CardColumns)
        {
            var lists = groups.Select(g => g.ToList()).Where(g => g.Count > 0).ToList();
            if (edit is not null) return EditableGroups(card, name, lists, edit, columns);
            if (IsRowOfFour(lists, columns))
            {
                // One more tile's width, so the four tiles are exactly as wide as three were.
                if (card.MaxWidth is > 44 and < double.PositiveInfinity)
                    card.MinWidth = card.MaxWidth = (card.MaxWidth - 44) / CardColumns * RowOfFour + 44;
                columns = RowOfFour;
            }
            else if (columns == CardColumns && lists.Sum(l => l.Count) is var count and > 0 and < CardColumns)
            {
                // Fewer tiles than a row: the card is only as wide as its tiles, with no empty cells.
                if (card.MaxWidth is > 44 and < double.PositiveInfinity)
                    card.MinWidth = card.MaxWidth = (card.MaxWidth - 44) / CardColumns * count + 44;
                lists = [lists.SelectMany(l => l).ToList()];
                columns = count;
            }
            else if (columns == CardColumns && lists.Count > 1 && lists.All(l => l.Count == 2))
            {
                // Pairs only: two across, each tile as wide as on a three-across card, never stretched over three.
                if (card.MaxWidth is > 44 and < double.PositiveInfinity)
                    card.MinWidth = card.MaxWidth = (card.MaxWidth - 44) / CardColumns * 2 + 44;
                columns = 2;
            }
            card.Resources["CardColumnsShown"] = columns;   // a flyout takes its tile width from this
            return GroupGrid(card, name, lists, columns).Strip;
        }

        /// <summary>The tile count a fixed card shows as one row (rule 1's exception).</summary>
        public const int RowOfFour = 4;

        // Exactly four tiles on a three-across card, laid out so some row holds a single tile.
        private static bool IsRowOfFour(List<List<CardTile>> lists, int columns)
            => columns == CardColumns && lists.Sum(l => l.Count) == RowOfFour && lists.Any(l => l.Count % CardColumns == 1);

        private static (Border Strip, TileGrid Tiles) GroupGrid(ContextMenu card, string name, List<List<CardTile>> lists, int columns, TileGrid? measureFrom = null, bool fillRows = true)
        {
            var cells = new List<CardTile?>();
            foreach (var list in lists)
            {
                if (list.Count == 0) continue;
                cells.AddRange(list);
                for (int pad = (columns - list.Count % columns) % columns; pad > 0; pad--) cells.Add(null);
            }
            // Equal columns, but each row only as tall as its own tiles: a UniformGrid gave every row the height of the
            // tallest (a tile with a shortcut line), which left a blank line under the rows without one.
            var grid = new TileGrid { MeasureFrom = measureFrom };
            for (int c = 0; c < columns; c++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int r = 0; r < (cells.Count + columns - 1) / columns; r++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var strip = Strip(card, name, grid, cells);
            for (int i = 0; i < grid.Children.Count; i++)
            {
                Grid.SetRow(grid.Children[i], i / columns);
                Grid.SetColumn(grid.Children[i], i % columns);
            }
            if (fillRows)
                for (int r = 0; r < grid.RowDefinitions.Count; r++)
                {
                    int tiles = cells.Skip(r * columns).Take(columns).Count(t => t is not null);
                    if (tiles < columns) grid.ShortRows.Add((r, [.. grid.Children.Cast<UIElement>().Skip(r * columns).Take(tiles)]));
                }
            if (measureFrom is not null)
                for (int c = 0; c < columns; c++)
                {
                    var spacer = new FrameworkElement { Height = 0, IsHitTestVisible = false, Focusable = false };
                    Grid.SetColumn(spacer, c);
                    grid.Children.Add(spacer);
                    grid.Spacers.Add(spacer);
                }
            return (strip, grid);
        }

        // A customizable card lays out every tile it has, spares included, in a hidden, zero-height copy of its grid. Any
        // tile can end up in any column once others hide, so the shown grid holds every column at least as wide as the
        // widest tile in that copy, through a zero-height spacer per column. Hiding or showing tiles never collapses the
        // card to two across, shifts a column, or changes the card's width.
        private sealed class TileGrid : Grid
        {
            public TileGrid? MeasureFrom { get; init; }
            public List<FrameworkElement> Spacers { get; } = [];
            public double[] ColumnWidths { get; private set; } = [];

            protected override Size MeasureOverride(Size constraint)
            {
                if (MeasureFrom is not null && MeasureFrom.ColumnWidths.Length == 0) MeasureFrom.Measure(new Size(constraint.Width, double.PositiveInfinity));
                if (MeasureFrom is not null)
                    for (int c = 0; c < Spacers.Count; c++)
                    {
                        double w = MeasureFrom.ColumnWidths.DefaultIfEmpty(0).Max();
                        if (Spacers[c].Width is double old && (double.IsNaN(old) || old != w)) Spacers[c].Width = w;
                    }
                var size = base.MeasureOverride(constraint);
                ColumnWidths = new double[ColumnDefinitions.Count];
                foreach (UIElement child in Children)
                    if (GetColumn(child) is int c && c < ColumnWidths.Length) ColumnWidths[c] = Math.Max(ColumnWidths[c], child.DesiredSize.Width);
                return size;
            }

            // The rows with fewer tiles than columns, which would otherwise end in empty cells.
            public List<(int Row, List<UIElement> Tiles)> ShortRows { get; } = [];

            // Two or more tiles on a short row share the whole width. One alone keeps its size and sits in the middle,
            // since stretched it would light up the whole row under the pointer.
            protected override Size ArrangeOverride(Size arrangeSize)
            {
                var size = base.ArrangeOverride(arrangeSize);
                foreach (var (row, tiles) in ShortRows)
                {
                    double width = arrangeSize.Width / (tiles.Count == 1 ? ColumnDefinitions.Count : tiles.Count);
                    double left = (arrangeSize.Width - width * tiles.Count) / 2;
                    for (int i = 0; i < tiles.Count; i++)
                        tiles[i].Arrange(new Rect(left + i * width, RowDefinitions[row].Offset, width, RowDefinitions[row].ActualHeight));
                }
                return size;
            }
        }

        // The customizable card grid (CardEdit).
        private static Border EditableGroups(ContextMenu card, string name, List<List<CardTile>> lists, CardEdit edit, int columns)
        {
            const string Version = "v2:";
            // The app clears and refills a card on every open, so this build first takes off the handlers the last
            // build left on the card. Without that, every open kept another tile tree and drawer alive.
            // Each grid on the card keeps its own, so a second grid on the same card leaves the first one working.
            if (card.GetValue(EditGridsProperty) is not Dictionary<string, EditGrid> grids)
                card.SetValue(EditGridsProperty, grids = []);
            // TryGetValue then Remove, not Remove(key, out value): the apps on .NET Framework have no such overload.
            if (grids.TryGetValue(edit.Key, out var last)) { grids.Remove(edit.Key); last.Unhook(); }
            // A grid from an earlier fill of the card that this fill did not build again is gone from the card too.
            foreach (var stale in grids.Where(g => g.Value.Root is not { } r || !OnCard(r, card)).ToList())
            {
                grids.Remove(stale.Key);
                stale.Value.Unhook();
            }
            var all = lists.SelectMany(g => g).GroupBy(t => t.Key).Select(g => g.First()).ToList();
            var byKey = all.ToDictionary(t => t.Key);
            // The card's tiles in the order they show. One can be dragged anywhere and leaves no gap. Every other
            // tile is in the drawer. Locked tiles always show. The default order is the groups one after another.
            var defaultOrder = all.Where(t => edit.Locked(t) || !edit.DefaultHidden(t)).Select(t => t.Key).ToList();
            var order = LoadOrder(edit.Load());
            List<string> LoadOrder(string? saved)
            {
                var shown = new List<string>();
                var stashed = new HashSet<string>();
                if (saved is not null && saved.StartsWith(Version, StringComparison.Ordinal))
                {
                    var parts = saved[Version.Length..].Split('/');
                    shown.AddRange(parts[0].Split(['|'], StringSplitOptions.RemoveEmptyEntries).Where(byKey.ContainsKey).Distinct());
                    if (parts.Length > 1) stashed.UnionWith(parts[1].Split(['|'], StringSplitOptions.RemoveEmptyEntries));
                }
                else if (saved is not null && saved.StartsWith("v1:", StringComparison.Ordinal))
                {
                    stashed.UnionWith(saved[3..].Split(['|'], StringSplitOptions.RemoveEmptyEntries));
                    shown.AddRange(all.Select(t => t.Key).Where(k => !stashed.Contains(k)));
                }
                else return [.. defaultOrder];
                // A locked tile always shows, and one the saved layout doesn't name (the app added it since) takes its
                // default side, at the end of the card.
                foreach (var t in all)
                    if (!shown.Contains(t.Key) && (edit.Locked(t) || (!stashed.Contains(t.Key) && !edit.DefaultHidden(t)))) shown.Add(t.Key);
                return shown;
            }
            bool Hidden(string key) => !order.Contains(key);
            bool editing = false;
            // After editing ends the card stays open until the next click: one outside closes it, one inside acts as
            // usual. Without this the card went back to closing on an outside click in the middle of the X's own
            // click, which lands over the drawer, outside the card, and the whole menu shut with the drawer.
            bool lingering = false;
            var owners = new Dictionary<UIElement, CardTile>();

            // The card keeps its three columns; nothing on it changes size in edit mode.
            var root = new Grid();
            var (fullStrip, full) = GroupGrid(card, name, lists, columns);
            var fullHost = new Border { Height = 0, ClipToBounds = true, Visibility = Visibility.Hidden, IsHitTestVisible = false, Focusable = false, VerticalAlignment = VerticalAlignment.Top, Child = fullStrip };
            root.Children.Add(fullHost);
            var gridHost = new Border();
            root.Children.Add(gridHost);
            var pencil = SmallButton("", edit.EditTip);
            // Top right, on the side the drawer slides out from.
            pencil.HorizontalAlignment = HorizontalAlignment.Right;
            pencil.VerticalAlignment = VerticalAlignment.Top;
            root.Children.Add(pencil);

            // The drawer: its own panel beside the card, its own shape and size, sliding out from behind the card's
            // right edge, or its left edge near the monitor's right side. It holds the tiles stashed away, two across and scrolling, under Reset to default and the
            // close X that ends editing, the same X the family's small windows close with.
            var drawerTiles = new Border { HorizontalAlignment = HorizontalAlignment.Left };
            var drawerHint = new TextBlock { Text = edit.HiddenHint, TextWrapping = TextWrapping.Wrap, FontSize = 11, Margin = new Thickness(4, 6, 4, 6), TextAlignment = TextAlignment.Center };
            drawerHint.SetResourceReference(TextBlock.ForegroundProperty, "DimTextBrush");
            var drawerTitle = new TextBlock { Text = edit.HiddenLabel, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
            drawerTitle.SetResourceReference(TextBlock.ForegroundProperty, "DimTextBrush");
            var reset = LinkButton(edit.ResetLabel, edit.ResetTip);
            reset.Margin = new Thickness(4, 0, 4, 0);
            DockPanel.SetDock(reset, Dock.Right);
            var done = CloseButton(edit.DoneTip);
            done.Margin = new Thickness(2, 0, 0, 0);
            DockPanel.SetDock(done, Dock.Right);
            var drawerHead = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            drawerHead.Children.Add(done);
            drawerHead.Children.Add(reset);
            drawerHead.Children.Add(drawerTitle);
            DockPanel.SetDock(drawerHead, Dock.Top);
            var drawerBody = new DockPanel();
            drawerBody.Children.Add(drawerHead);
            var scroller = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = new StackPanel { Children = { drawerHint, drawerTiles } } };
            drawerBody.Children.Add(scroller);
            var slide = new TranslateTransform();
            // Open on the card side: no border and square corners where it joins the card, so the two read as one shape.
            // The same film grain as the card surface, so the drawer reads as the card's own material.
            var grain = new Border { IsHitTestVisible = false };
            grain.SetResourceReference(UIElement.OpacityProperty, "GrainOpacity");
            grain.SetResourceReference(Border.BackgroundProperty, "GrainTileBrush");
            drawerBody.Margin = new Thickness(7);
            var drawerFace = new Border { BorderThickness = new Thickness(0, 1, 1, 1), Child = new Grid { Children = { grain, drawerBody } } };
            drawerFace.SetResourceReference(Border.BackgroundProperty, "MenuBackgroundBrush");
            // The menu's own bevels on a flat theme (98SE), as the card template draws them, minus the joined side.
            var bevels = new (string Brush, string Thickness, bool Inner)[]
            {
                ("MenuBevelLightBrush", "MenuBevelLightThickness", true), ("MenuBevelDarkBrush", "MenuBevelDarkThickness", true),
                ("MenuBevel2LightBrush", "MenuBevel2LightThickness", false), ("MenuBevel2DarkBrush", "MenuBevel2DarkThickness", false),
            }.Select(b =>
            {
                var bevel = new Border { IsHitTestVisible = false };
                bevel.SetResourceReference(Border.BorderBrushProperty, b.Brush);
                return (Line: bevel, b.Thickness, b.Inner);
            }).ToList();
            var slideHost = new Grid { RenderTransform = slide };
            slideHost.Children.Add(drawerFace);
            foreach (var (bevel, _, _) in bevels) slideHost.Children.Add(bevel);
            var drawerClip = new Border { ClipToBounds = true, Child = slideHost };
            var drawer = new Popup
            {
                AllowsTransparency = true, StaysOpen = true, Placement = PlacementMode.Relative, PlacementTarget = card,
                Child = drawerClip, Focusable = false,
            };
            TextOptions.SetTextFormattingMode(drawerClip, TextFormattingMode.Display);
            root.Children.Add(drawer);   // takes no room; keeps the drawer in the card's tree for resources and lookups
            // Keyboard focus never goes into the drawer. The drawer is a popup of its own, and focus inside it reads to
            // WPF's menu code as focus leaving the menu, which shuts the card (SN01, 2026-11-21). So while the keyboard is
            // on Reset, a drawer tile or the X, focus waits on this sink on the card, named after that spot, and the
            // cursor draws the spot the way keyboard focus would.
            var sink = new Control { Width = 0, Height = 0, Focusable = true, IsTabStop = false, FocusVisualStyle = null };
            root.Children.Add(sink);
            UIElement? cursor = null;

            // While a tile is dragged both surfaces show where it would land: the preview order, with the dragged tile
            // dimmed in its spot on the card or in the drawer.
            // The picked-up tile follows the pointer, drawn on the card's hover face on a layer over the card or over the
            // drawer, whichever the pointer is on. It is drawn inside the two surfaces, never in a window of its own.
            var ghost = new Border { IsHitTestVisible = false, Opacity = 0.95, BorderThickness = new Thickness(1), Tag = "DragGhost" };
            ghost.SetResourceReference(Border.BackgroundProperty, "MenuHoverBrush");
            ghost.SetResourceReference(Border.BorderBrushProperty, "PrimaryBrush");
            ghost.SetResourceReference(Border.CornerRadiusProperty, "SmallCornerRadius");
            var cardLayer = new Canvas { IsHitTestVisible = false };
            root.Children.Add(cardLayer);
            var drawerLayer = new Canvas { IsHitTestVisible = false };
            slideHost.Children.Add(drawerLayer);
            List<string>? preview = null;
            string? draggedKey = null;
            // What each surface last drew, so a drag rebuilds only the surface whose tiles changed.
            List<string>? cardDrawn = null, drawerDrawn = null;
            string? cardDragged = null, drawerDragged = null;
            void Rebuild()
            {
                var before = Positions();
                var view = preview ?? order;
                // One run of tiles in the user's order: nothing leaves a gap, so taking a tile away slides the rest up.
                if (cardDrawn is null || !cardDrawn.SequenceEqual(view) || cardDragged != draggedKey || draggedKey is null)
                {
                    foreach (var el in owners.Keys.Where(gridHost.IsAncestorOf).ToList()) owners.Remove(el);
                    var shown = view.Select(k => byKey[k]).ToList();
                    var (strip, tiles) = GroupGrid(card, name, shown.Count > 0 ? [shown] : [], columns, full);
                    foreach (UIElement el in tiles.Children)
                        if (TileOf(el) is { } tile)
                        {
                            owners[el] = tile;
                            if (editing) PrepareForEdit(el, tile);
                        }
                    gridHost.Child = strip;
                    cardDrawn = view.ToList();
                    cardDragged = draggedKey;
                }
                // The drawer's own grid, two across, each row only as tall as its tiles, like the card's.
                // Alphabetical by the name the tile shows, so a stocked drawer reads like an index. A card tile held over
                // the drawer lights the drawer up and goes in on release; it isn't shuffled into the list meanwhile.
                var stashed = all.Where(t => !view.Contains(t.Key) && (t.Key != draggedKey || !order.Contains(t.Key)))
                    .OrderBy(t => t.Shown ?? t.Caption, StringComparer.CurrentCultureIgnoreCase).ToList();
                var stashedKeys = stashed.Select(t => t.Key).ToList();
                if (drawerDrawn is null || !drawerDrawn.SequenceEqual(stashedKeys) || drawerDragged != draggedKey || draggedKey is null)
                {
                    foreach (var el in owners.Keys.Where(drawerTiles.IsAncestorOf).ToList()) owners.Remove(el);
                    var (drawerStrip, tiles) = GroupGrid(card, name, stashed.Count > 0 ? [stashed] : [], 2, fillRows: false);
                    foreach (UIElement el in tiles.Children)
                        if (TileOf(el) is { } tile)
                        {
                            owners[el] = tile;
                            PrepareForEdit(el, tile);
                        }
                    drawerTiles.Child = drawerStrip;
                    drawerDrawn = stashedKeys;
                    drawerDragged = draggedKey;
                    drawerHint.Visibility = stashed.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                }
                reset.IsEnabled = !order.SequenceEqual(defaultOrder);
                if (drawer.IsOpen && draggedKey is null) PlaceDrawer();
                Glide(before);
            }

            // Where each tile sits now, on the card or in the drawer, as drawn (a tile still gliding counts where it is).
            Dictionary<string, (bool InDrawer, Point At)> Positions()
            {
                var at = new Dictionary<string, (bool, Point)>();
                if (!editing) return at;
                foreach (var (el, t) in owners.Select(o => (o.Key, o.Value)))
                {
                    bool inDrawer = drawerTiles.IsAncestorOf(el);
                    if (inDrawer && !drawer.IsOpen) continue;
                    at[t.Key] = (inDrawer, el.TranslatePoint(new Point(), inDrawer ? drawerTiles : gridHost));
                }
                return at;
            }

            // With motion off, or glides dropped, tiles and the drawer are simply where they belong.
            static bool Glides() => KillerPDF.Controls.Anim.Enabled && KillerPDF.Controls.Anim.Travel > 0;

            // Every tile that stayed on the same side slides from where it was to its new spot.
            void Glide(Dictionary<string, (bool InDrawer, Point At)> before)
            {
                if (before.Count == 0 || !Glides()) return;
                root.UpdateLayout();
                if (drawer.IsOpen) drawerClip.UpdateLayout();
                var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
                foreach (var (el, t) in owners.Select(o => (o.Key, o.Value)))
                {
                    bool inDrawer = drawerTiles.IsAncestorOf(el);
                    if (!before.TryGetValue(t.Key, out var was) || was.InDrawer != inDrawer) continue;
                    var now = el.TranslatePoint(new Point(), inDrawer ? drawerTiles : gridHost);
                    double dx = was.At.X - now.X, dy = was.At.Y - now.Y;
                    if (Math.Abs(dx) < 0.5 && Math.Abs(dy) < 0.5) continue;
                    var shift = new TranslateTransform(dx, dy);
                    el.RenderTransform = shift;
                    var length = KillerPDF.Controls.Anim.Length(KillerPDF.Controls.Anim.TileMs);
                    shift.BeginAnimation(TranslateTransform.XProperty, new System.Windows.Media.Animation.DoubleAnimation(0, length) { EasingFunction = ease });
                    shift.BeginAnimation(TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(0, length) { EasingFunction = ease });
                }
            }

            double tileWidth = 0;
            bool doneHot = false;
            // Which side of the card the drawer opens on. It opens on the right; a card too near the right edge of its
            // monitor for the drawer to fit there gets it on the left instead, mirrored, so it still slides out from
            // behind the card's own edge. The side is chosen here rather than left to WPF's flip, which moved the
            // drawer left of the card's shadow halo while it still slid in from the left.
            bool onLeft = false;
            void PlaceDrawer()
            {
                // The card's visible face sits inside its shadow halo. The drawer is attached to that face's edge,
                // covering the card's border where they meet. It starts just under the card's top corner and never runs
                // past its bottom one: a full drawer scrolls instead.
                card.UpdateLayout();
                var face = Descendants(card).OfType<Border>().FirstOrDefault(b => ReferenceEquals(b.BorderBrush, card.BorderBrush) && b.BorderThickness.Left > 0);
                Rect r = face is not null && card.IsAncestorOf(face) ? face.TransformToAncestor(card).TransformBounds(new Rect(face.RenderSize)) : new Rect(card.RenderSize);
                var radius = card.TryFindResource("MenuCornerRadius") is CornerRadius cr ? cr : new CornerRadius(0);
                double inset = Math.Max(4, Math.Max(radius.TopRight, radius.BottomRight));
                double room = Math.Max(60, r.Height - 2 * inset);
                drawerTiles.Width = 2 * tileWidth;
                drawerHint.MaxWidth = 2 * tileWidth;
                drawerFace.MaxHeight = room;
                drawerFace.MinHeight = Math.Min(120, room);
                drawerFace.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                double width = drawerFace.DesiredSize.Width;
                // While the drawer is open its side stays put; a rebuild during editing never swaps it across the card.
                if (!drawer.IsOpen) onLeft = !FitsRightOfCard(card, r.Right, width);
                // Open on the card side: no border and square corners where it joins the card.
                drawerFace.CornerRadius = onLeft
                    ? new CornerRadius(radius.TopLeft, 0, 0, radius.BottomLeft)
                    : new CornerRadius(0, radius.TopRight, radius.BottomRight, 0);
                drawerFace.BorderThickness = onLeft ? new Thickness(1, 1, 0, 1) : new Thickness(0, 1, 1, 1);
                // A flat theme (98SE) has no accent edge on its menus: the drawer takes the menu's border and bevels.
                bool flat = card.TryFindResource("UseDialogCaption") is true;
                drawerFace.SetResourceReference(Border.BorderBrushProperty, flat ? "MenuBorderBrush" : "PrimaryBrush");
                var innerMargin = card.TryFindResource("MenuBevelInnerMargin") is Thickness im ? im : new Thickness(0);
                foreach (var (bevel, thicknessKey, inner) in bevels)
                {
                    var t = card.TryFindResource(thicknessKey) is Thickness th ? th : new Thickness(0);
                    bevel.BorderThickness = onLeft ? new Thickness(t.Left, t.Top, 0, t.Bottom) : new Thickness(0, t.Top, t.Right, t.Bottom);
                    bevel.Margin = !inner ? new Thickness(0)
                        : onLeft ? new Thickness(innerMargin.Left, innerMargin.Top, 0, innerMargin.Bottom)
                        : new Thickness(0, innerMargin.Top, innerMargin.Right, innerMargin.Bottom);
                }
                grain.CornerRadius = onLeft
                    ? new CornerRadius(Math.Max(0, radius.TopLeft - 1), 0, 0, Math.Max(0, radius.BottomLeft - 1))
                    : new CornerRadius(0, Math.Max(0, radius.TopRight - 1), Math.Max(0, radius.BottomRight - 1), 0);
                // The drawer's column of pixels next to the card lies over the card's border; it is clipped away so the
                // card's border shows unbroken between the card and the drawer.
                if (onLeft)
                {
                    double seam = face?.BorderThickness.Left ?? 0;
                    drawer.HorizontalOffset = r.Left + seam - width;
                    drawerClip.Clip = new RectangleGeometry(new Rect(0, 0, Math.Max(0, width - seam), 100000));
                }
                else
                {
                    double seam = face?.BorderThickness.Right ?? 0;
                    drawer.HorizontalOffset = r.Right - seam;
                    drawerClip.Clip = new RectangleGeometry(new Rect(seam, 0, 100000, 100000));
                }
                drawer.VerticalOffset = r.Top + inset;
            }

            void PrepareForEdit(UIElement el, CardTile t)
            {
                // While editing a tile is something to move, not a command: every tile takes the pointer (a dimmed Paste
                // too), and a locked one says it always shows.
                // An open hand says the tile can be picked up; a locked tile keeps the arrow.
                foreach (var b in Descendants(el).OfType<Button>()) { b.IsEnabled = true; b.Cursor = edit.Locked(t) ? Cursors.Arrow : GrabCursor; }
                if (el is FrameworkElement fe) fe.Cursor = edit.Locked(t) ? Cursors.Arrow : GrabCursor;
                if (edit.Locked(t)) { el.Opacity = 0.45; if (el is FrameworkElement locked) locked.ToolTip = edit.LockedTip; }
                // The held tile's landing spot shows the tile faintly under the one following the pointer.
                if (t.Key == draggedKey) el.Opacity = 0.5;
            }

            void Persist() => edit.Save(SavedLayout(order, [.. all.Select(t => t.Key).Where(Hidden)],
                [.. all.Select(t => t.Key)], defaultOrder, edit.Load()));

            // A click or the keyboard: a card tile goes to the drawer, a drawer tile to the end of the card.
            void Move(CardTile t, bool hide)
            {
                if (edit.Locked(t) || hide == Hidden(t.Key)) return;
                if (hide) order.Remove(t.Key);
                else order.Add(t.Key);
                Persist();
                Rebuild();
            }

            void ResetLayout() { order.Clear(); order.AddRange(defaultOrder); Persist(); Rebuild(); }

            // What was saved when the pencil opened editing. Every move is saved as it is made, so Esc puts this back.
            string? savedBefore = null;
            void CancelEditing()
            {
                order.Clear();
                order.AddRange(LoadOrder(savedBefore));
                edit.Save(savedBefore);
                SetEditing(false);
            }

            void SetEditing(bool on, bool animate = true)
            {
                EndDrag();
                SetCursor(null);
                if (on && !editing) savedBefore = edit.Load();
                // Another grid on the card that is being edited ends first, since the card has one edit flag.
                if (on)
                    foreach (var other in grids.Where(g => g.Key != edit.Key).Select(g => g.Value).ToList())
                        other.EndEditing();
                editing = on;
                card.SetValue(IsEditingProperty, on);
                card.StaysOpen = true;
                lingering = !on;
                // The pencil opens editing; while editing it steps aside, and the drawer's X or Esc is the way out.
                pencil.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
                HotDone(false);
                Rebuild();
                if (on)
                {
                    card.SetResourceReference(Control.BorderBrushProperty, "PrimaryBrush");
                    // The drawer is two of the card's tiles wide and as tall as what it holds, up to the card's own
                    // height; it slides out from under the card.
                    card.UpdateLayout();
                    tileWidth = Math.Max(54, owners.Keys.OfType<FrameworkElement>().Where(e => gridHost.IsAncestorOf(e)).Select(e => e.ActualWidth).DefaultIfEmpty(0).Max());
                    PlaceDrawer();
                    double width = drawerFace.DesiredSize.Width;
                    drawer.IsOpen = true;
                    // It comes out from behind the edge it joins: rightward on the right, leftward on the left.
                    slide.BeginAnimation(TranslateTransform.XProperty, !Glides() ? null : new System.Windows.Media.Animation.DoubleAnimation(onLeft ? width : -width, 0, KillerPDF.Controls.Anim.Length(KillerPDF.Controls.Anim.DrawerMs))
                    { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } });
                }
                else
                {
                    card.ClearValue(Control.BorderBrushProperty);
                    if (!animate || !Glides() || !drawer.IsOpen) { slide.BeginAnimation(TranslateTransform.XProperty, null); drawer.IsOpen = false; HoldMouse(); return; }
                    // Slides back in under the card, then closes.
                    var tuck = new System.Windows.Media.Animation.DoubleAnimation(onLeft ? drawerFace.ActualWidth : -drawerFace.ActualWidth, KillerPDF.Controls.Anim.Length())
                    { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseIn } };
                    tuck.Completed += (_, _) => { if (!editing) { slide.BeginAnimation(TranslateTransform.XProperty, null); drawer.IsOpen = false; HoldMouse(); } };
                    slide.BeginAnimation(TranslateTransform.XProperty, tuck);
                }
            }

            pencil.Click += (_, _) => { if (!editing) SetEditing(true); };
            reset.Click += (_, _) => ResetLayout();
            done.Click += (_, _) => { if (editing) SetEditing(false); };
            drawerClip.MouseLeave += (_, _) => { HotDone(false); HotReset(false); };
            RoutedEventHandler closed = (_, _) =>
            {
                EndDrag();
                if (editing) SetEditing(false, animate: false);
                lingering = false;
                card.StaysOpen = false;
            };
            card.Closed += closed;
            // The card keeps the mouse once the drawer is gone, so the next click anywhere reaches it.
            void HoldMouse()
            {
                if (!lingering || !card.IsOpen) return;
                if (Mouse.Captured is DependencyObject held && (held == card || card.IsAncestorOf(held))) return;
                Mouse.Capture(card, CaptureMode.SubTree);
            }
            var linger = new MouseButtonEventHandler((_, e) =>
            {
                if (!lingering) return;
                lingering = false;
                card.StaysOpen = false;
                if (card.InputHitTest(e.GetPosition(card)) is null) { card.IsOpen = false; e.Handled = true; }
            });
            card.AddHandler(UIElement.PreviewMouseDownEvent, linger, true);

            // The card holds the mouse while it is open, so the drawer's clicks arrive at the card: both surfaces are
            // hit-tested by position. Drag a tile between them; a click without a drag moves it to the other side.
            CardTile? pressed = null;
            UIElement? pressedEl = null;
            Point start = default, grab = default;
            bool dragging = false, scrubbing = false, drawerLit = false;
            // The card holds the mouse, so the X never sees the pointer arrive: its red hover follows the pointer here.
            // The Reset link underlines under the pointer, for the same reason.
            // The keyboard cursor shows the same way, so Tab into the drawer lands somewhere you can see.
            void HotReset(bool on)
            {
                if (reset.Content is TextBlock text) text.TextDecorations = (on || ReferenceEquals(cursor, reset)) && reset.IsEnabled ? TextDecorations.Underline : null;
            }
            void HotDone(bool on)
            {
                on = on || ReferenceEquals(cursor, done);
                if (on == doneHot) return;
                doneHot = on;
                // Only the glyph's color: the style's own Foreground comes back when the hover ends.
                if (on) done.SetResourceReference(Control.ForegroundProperty, "AboutCloseHoverFg");
                else done.ClearValue(Control.ForegroundProperty);
            }
            bool Over(MouseEventArgs e, FrameworkElement el)
            {
                if (!drawer.IsOpen || !el.IsVisible) return false;
                var p = e.GetPosition(el);
                return p.X >= 0 && p.Y >= 0 && p.X <= el.ActualWidth && p.Y <= el.ActualHeight;
            }
            ScrollBar? Bar() => Descendants(scroller).OfType<ScrollBar>().FirstOrDefault(b => b.Orientation == Orientation.Vertical && b.IsVisible);
            void Scrub(MouseEventArgs e)
            {
                if (Bar() is not { } bar) return;
                double f = e.GetPosition(bar).Y / Math.Max(1, bar.ActualHeight);
                f = f < 0 ? 0 : f > 1 ? 1 : f;
                scroller.ScrollToVerticalOffset(f * scroller.ScrollableHeight);
            }
            bool OverDrawer(MouseEventArgs e)
            {
                if (!drawer.IsOpen) return false;
                var p = e.GetPosition(drawerFace);
                return p.X >= 0 && p.Y >= 0 && p.X <= drawerFace.ActualWidth && p.Y <= drawerFace.ActualHeight;
            }
            DependencyObject? HitAt(MouseEventArgs e)
            {
                if (OverDrawer(e)) return drawerFace.InputHitTest(e.GetPosition(drawerFace)) as DependencyObject;
                var p = e.GetPosition(root);
                return p.X >= 0 && p.Y >= 0 && p.X <= root.ActualWidth && p.Y <= root.ActualHeight ? root.InputHitTest(p) as DependencyObject : null;
            }
            CardTile? Owner(DependencyObject? d)
            {
                for (; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
                    if (d is UIElement u && owners.TryGetValue(u, out var t)) { pressedEl = u; return t; }
                return null;
            }
            bool Within(DependencyObject? d, DependencyObject parent)
            {
                for (; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
                    if (d == parent) return true;
                return false;
            }
            // A mouse event over the drawer reaches both the drawer and the card (the drawer sits in the card's tree), so
            // each event is handled once.
            RoutedEventArgs? seen = null;
            bool Fresh(RoutedEventArgs e) { if (ReferenceEquals(e, seen)) return false; seen = e; return true; }
            void Down(object? sender, MouseButtonEventArgs e)
            {
                if (!editing || e.ChangedButton != MouseButton.Left || !Fresh(e)) return;
                SetCursor(null);
                // The element under the click when the event reaches it directly, else the surface under the pointer.
                var src = e.OriginalSource as DependencyObject;
                var hit = Owner(src) is not null || Within(src, reset) || Within(src, done) ? src : HitAt(e);
                if (Within(hit, done) || Over(e, done)) { SetEditing(false); e.Handled = true; return; }
                if (Within(hit, reset)) { if (reset.IsEnabled) ResetLayout(); e.Handled = true; return; }
                // The drawer's scroll bar: the card holds the mouse, so a press on it scrolls to that spot and a drag
                // follows the pointer.
                if (Bar() is { } bar && Over(e, bar)) { scrubbing = true; Scrub(e); e.Handled = true; return; }
                if (!Press(Screen(e), hit)) { if (OverDrawer(e)) e.Handled = true; return; }
                e.Handled = true;
            }
            void MoveMouse(object? sender, MouseEventArgs e)
            {
                if (!editing || !Fresh(e)) return;
                HotDone(Over(e, done));
                HotReset(Over(e, reset));
                if (scrubbing) { if (e.LeftButton == MouseButtonState.Pressed) Scrub(e); else scrubbing = false; return; }
                if (pressed is null) return;
                if (e.LeftButton != MouseButtonState.Pressed) { Release(Screen(e)); return; }
                Drag(Screen(e));
            }
            void Up(object? sender, MouseButtonEventArgs e)
            {
                if (!Fresh(e)) return;
                if (scrubbing) { scrubbing = false; e.Handled = true; return; }
                if (pressed is null) return;
                Release(Screen(e));
                e.Handled = true;
            }

            // The card and the drawer are separate popups, so a drag is tracked in screen points.
            Point Screen(MouseEventArgs e) => card.PointToScreen(e.GetPosition(card));
            bool Inside(FrameworkElement el, Point screen)
            {
                if (PresentationSource.FromVisual(el) is null) return false;
                var p = el.PointFromScreen(screen);
                return p.X >= 0 && p.Y >= 0 && p.X <= el.ActualWidth && p.Y <= el.ActualHeight;
            }
            bool OnDrawer(Point screen) => drawer.IsOpen && Inside(drawerFace, screen);
            DependencyObject? HitAtScreen(Point screen) =>
                OnDrawer(screen) ? drawerFace.InputHitTest(drawerFace.PointFromScreen(screen)) as DependencyObject
                : Inside(root, screen) ? root.InputHitTest(root.PointFromScreen(screen)) as DependencyObject : null;

            bool Press(Point screen, DependencyObject? hit)
            {
                if (!editing) return false;
                pressed = Owner(hit ?? HitAtScreen(screen));
                if (pressed is null) return false;
                start = screen;
                dragging = false;
                return true;
            }

            void Drag(Point screen)
            {
                if (pressed is null || edit.Locked(pressed)) return;
                if (!dragging)
                {
                    if ((card.PointFromScreen(screen) - card.PointFromScreen(start)).Length < 4) return;
                    PickUp();
                }
                bool overDrawer = OnDrawer(screen);
                PlaceGhost(screen, overDrawer);
                if (overDrawer != drawerLit)
                {
                    drawerLit = overDrawer;
                    drawerFace.SetResourceReference(Border.BackgroundProperty, overDrawer ? "MenuHoverBrush" : "MenuBackgroundBrush");
                }
                var next = overDrawer ? order.Where(k => k != pressed.Key).ToList() : Landing(screen);
                if (preview is not null && next.SequenceEqual(preview)) return;
                preview = next;
                Rebuild();
            }

            // The card order with the dragged tile where the pointer is: in the spot of the tile under it, which slides
            // aside, or at the end past the last tile. Outside both surfaces the last spot holds.
            List<string> Landing(Point screen)
            {
                var view = preview ?? order;
                if (pressed is null || !Inside(gridHost, screen) || gridHost.Child is not Border { Child: Panel grid }) return view;
                var p = grid.PointFromScreen(screen);
                string? target = null;
                foreach (var (el, t) in owners.Select(o => (o.Key, o.Value)))
                    if (el is FrameworkElement fe && grid.Children.Contains(fe) && new Rect((Point)VisualTreeHelper.GetOffset(fe), fe.RenderSize).Contains(p)) { target = t.Key; break; }
                var next = view.ToList();
                int from = next.IndexOf(pressed.Key);
                if (target is null)
                {
                    if (from >= 0) return view;   // between tiles on the card: the tile stays where it is shown
                    next.Add(pressed.Key);
                    return next;
                }
                if (target == pressed.Key) return view;
                int to = next.IndexOf(target);
                if (from >= 0) next.RemoveAt(from);
                next.Insert(to, pressed.Key);
                return next;
            }

            void PlaceGhost(Point screen, bool overDrawer)
            {
                if (ghost.Child is null) return;
                var layer = overDrawer ? drawerLayer : cardLayer;
                if (ghost.Parent != layer)
                {
                    (ghost.Parent as Panel)?.Children.Remove(ghost);
                    layer.Children.Add(ghost);
                }
                var p = layer.PointFromScreen(screen);
                Canvas.SetLeft(ghost, p.X - grab.X);
                Canvas.SetTop(ghost, p.Y - grab.Y);
            }

            void PickUp()
            {
                dragging = true;
                draggedKey = pressed!.Key;
                if (pressedEl is FrameworkElement fe && fe.ActualWidth > 0)
                {
                    grab = fe.PointFromScreen(start);
                    // A live copy of the tile, built the way the card builds its tiles, so its icon and label always show.
                    var copy = GroupGrid(card, name, [[pressed]], 1).Strip;
                    copy.Margin = new Thickness(0);
                    ghost.Child = copy;
                    ghost.Width = fe.ActualWidth;
                    ghost.Height = fe.ActualHeight;
                }
                // The hand closes on the tile for as long as it is held.
                Mouse.OverrideCursor = GrabbingCursor;
                if (Mouse.Captured is not DependencyObject held || (held != card && !card.IsAncestorOf(held))) Mouse.Capture(card, CaptureMode.SubTree);
            }

            void Release(Point screen)
            {
                if (pressed is null) return;
                var t = pressed;
                bool moved = dragging;
                if (moved) Drag(screen);
                var landed = preview;
                EndDrag();
                if (!moved) { Move(t, !Hidden(t.Key)); return; }
                if (landed is not null && !landed.SequenceEqual(order))
                {
                    order.Clear();
                    order.AddRange(landed);
                    Persist();
                }
                Rebuild();
            }

            void EndDrag()
            {
                pressed = null;
                dragging = false;
                preview = null;
                draggedKey = null;
                (ghost.Parent as Panel)?.Children.Remove(ghost);
                ghost.Child = null;
                if (ReferenceEquals(Mouse.OverrideCursor, GrabbingCursor)) Mouse.OverrideCursor = null;
                drawerLit = false;
                drawerFace.SetResourceReference(Border.BackgroundProperty, "MenuBackgroundBrush");
            }
            // Test hook: drives the drag in screen points the way the mouse does.
            root.SetValue(EditDriverProperty, new EditDriver(s => Press(s, null), Drag, Release, () => order.ToList(), on => { if (on != editing) SetEditing(on, animate: false); }));
            // Both surfaces listen: the card while it holds the mouse, the drawer when it gets the events itself.
            var down = new MouseButtonEventHandler(Down);
            var move = new MouseEventHandler(MoveMouse);
            var up = new MouseButtonEventHandler(Up);
            // The wheel scrolls the drawer while the pointer is over it.
            var wheel = new MouseWheelEventHandler((_, e) =>
            {
                if (!editing || !OverDrawer(e)) return;
                WheelScroll.By(scroller, -WheelScroll.Step(e.Delta, SystemParameters.WheelScrollLines, scroller.ViewportHeight));
                e.Handled = true;
            });
            foreach (UIElement surface in new UIElement[] { card, drawerClip })
            {
                surface.AddHandler(UIElement.PreviewMouseDownEvent, down, true);
                surface.AddHandler(UIElement.PreviewMouseMoveEvent, move, true);
                surface.AddHandler(UIElement.PreviewMouseUpEvent, up, true);
                surface.AddHandler(UIElement.PreviewMouseWheelEvent, wheel, true);
            }
            // Keyboard, while editing: Enter or Space moves the tile the keyboard is on between the card and the drawer,
            // and the keyboard follows it there; Alt+Left and Alt+Right move a card tile one slot, Alt+Up and Alt+Down one
            // row, saved like a drag. Focus stays on the moved tile and a screen reader hears its new place. Tab and
            // Shift+Tab walk one ring: the card's tiles, Reset, the drawer's tiles and the X, so a tile hidden from the
            // keyboard comes back from the keyboard. In the drawer that walk is the cursor, focus staying on the sink.
            var announcer = new TextBlock { Height = 0, Width = 0, Opacity = 0, IsHitTestVisible = false, Focusable = false };
            AutomationProperties.SetLiveSetting(announcer, AutomationLiveSetting.Polite);
            root.Children.Add(announcer);
            void Announce(string text)
            {
                announcer.Text = text;
                AutomationProperties.SetName(announcer, text);
                (System.Windows.Automation.Peers.UIElementAutomationPeer.FromElement(announcer)
                    ?? System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(announcer))
                    ?.RaiseAutomationEvent(System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged);
            }
            bool Shift(CardTile t, int by)
            {
                int from = order.IndexOf(t.Key);
                if (from < 0 || edit.Locked(t)) return false;
                int to = Math.Max(0, Math.Min(order.Count - 1, from + by));
                if (to == from) return true;
                order.RemoveAt(from);
                order.Insert(to, t.Key);
                Persist();
                Rebuild();
                // The rebuilt tile takes focus, keyboard and the card's own focus scope both, so the next Alt+arrow
                // moves it again.
                if (owners.FirstOrDefault(o => o.Value.Key == t.Key && gridHost.IsAncestorOf(o.Key)).Key is { } moved
                    && (moved as Button ?? Descendants(moved).OfType<Button>().FirstOrDefault()) is { } face)
                {
                    FocusManager.SetFocusedElement(FocusManager.GetFocusScope(face), face);
                    face.Focus();
                }
                Announce(string.Format(CultureInfo.CurrentCulture, edit.MovedText, t.Shown ?? t.Caption.TrimEnd('.', '…').TrimEnd(), to + 1, order.Count));
                return true;
            }
            root.PreviewKeyDown += (_, e) =>
            {
                if (!editing || Owner(e.OriginalSource as DependencyObject ?? Keyboard.FocusedElement as DependencyObject) is not { } t) return;
                // Alt+arrow arrives as a system key, the arrow in SystemKey.
                var key = e.Key == Key.System ? e.SystemKey : e.Key;
                bool alt = e.Key == Key.System || (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
                int by = !alt ? 0 : TileStep(key, columns, root.FlowDirection);
                if (by != 0) { if (Shift(t, by)) e.Handled = true; return; }
                if (e.Key is not (Key.Enter or Key.Space)) return;
                Move(t, !Hidden(t.Key));
                Aim(owners.FirstOrDefault(o => o.Value.Key == t.Key).Key);
                e.Handled = true;
            };

            // Focus on a tile's button, or on the pencil, Reset or the X, in keyboard focus and the card's focus scope.
            bool FocusOn(UIElement? el)
            {
                if (el is null) return false;
                root.UpdateLayout();
                if (drawer.IsOpen) drawerClip.UpdateLayout();
                if (Descendants(el).OfType<Button>().FirstOrDefault() is not { } face) return false;
                FocusManager.SetFocusedElement(FocusManager.GetFocusScope(face), face);
                return face.Focus();
            }
            // The keyboard's spot: a card tile or the pencil takes real focus; Reset, a drawer tile or the X takes the
            // cursor while focus waits on the sink, which carries the spot's name so a screen reader says where it is.
            void Aim(UIElement? el)
            {
                if (el is null) return;
                if (!drawerClip.IsAncestorOf(el)) { SetCursor(null); FocusOn(el); return; }
                root.UpdateLayout();
                drawerClip.UpdateLayout();
                var face = Descendants(el).OfType<Button>().FirstOrDefault();
                string said = face is null ? "" : AutomationProperties.GetName(face);
                AutomationProperties.SetName(sink, said);
                bool had = sink.IsKeyboardFocused;
                FocusManager.SetFocusedElement(FocusManager.GetFocusScope(sink), sink);
                sink.Focus();
                SetCursor(el);
                face?.BringIntoView();
                // Focus already on the sink raises no focus change, so the new spot is announced instead.
                if (had) Announce(said);
            }
            void SetCursor(UIElement? el)
            {
                var was = cursor;
                cursor = el;
                if (el is null) card.ClearValue(KeyboardCursorProperty);
                else card.SetValue(KeyboardCursorProperty, el);
                if (!ReferenceEquals(was, el)) Paint(was);
                Paint(el);
            }
            // The X turns red and Reset underlines, as under the pointer; a drawer tile takes the accent edge a
            // focused tile shows.
            void Paint(UIElement? el)
            {
                if (el is null) return;
                if (ReferenceEquals(el, reset)) HotReset(false);
                else if (ReferenceEquals(el, done)) HotDone(false);
                else if (Descendants(el).OfType<Button>().FirstOrDefault() is { } face && face.Template?.FindName("Bd", face) is Border bd)
                {
                    if (ReferenceEquals(el, cursor)) bd.SetResourceReference(Border.BorderBrushProperty, "PrimaryBrush");
                    else bd.ClearValue(Border.BorderBrushProperty);
                }
            }
            IEnumerable<UIElement> TilesOn(Border host) =>
                host.Child is Border { Child: Panel panel } ? panel.Children.OfType<UIElement>().Where(owners.ContainsKey) : [];
            List<UIElement> Ring()
            {
                var ring = TilesOn(gridHost).ToList();
                if (reset.IsEnabled) ring.Add(reset);
                ring.AddRange(TilesOn(drawerTiles));
                ring.Add(done);
                return ring;
            }
            void Step(bool back)
            {
                var ring = Ring();
                var focused = Keyboard.FocusedElement as DependencyObject;
                int at = cursor is not null ? ring.IndexOf(cursor)
                    : ring.FindIndex(el => focused is not null && (ReferenceEquals(el, focused) || (focused is Visual v && el.IsAncestorOf(v))));
                int next = at < 0 ? (back ? ring.Count - 1 : 0) : (at + (back ? -1 : 1) + ring.Count) % ring.Count;
                Aim(ring[next]);
            }
            // On the card itself, so it also sees keys while focus sits on the card, the pencil or the drawer.
            KeyEventHandler keys = (_, e) =>
            {
                var focused = Keyboard.FocusedElement;
                if (!editing)
                {
                    // The pencil from the keyboard opens editing on the card's first tile.
                    if (ReferenceEquals(focused, pencil) && e.Key is Key.Enter or Key.Space)
                    {
                        SetEditing(true);
                        Aim(Ring()[0]);
                        e.Handled = true;
                    }
                    // Editing leaves the card open until the next click, and WPF's own Esc stops at such a card.
                    else if (e.Key == Key.Escape && lingering)
                    {
                        lingering = false;
                        card.StaysOpen = false;
                        card.IsOpen = false;
                        e.Handled = true;
                    }
                    return;
                }
                if (e.Key == Key.Escape) { CancelEditing(); FocusOn(pencil); e.Handled = true; return; }
                if (e.Key == Key.Tab) { Step((Keyboard.Modifiers & ModifierKeys.Shift) != 0); e.Handled = true; return; }
                // On a card tile the root's handler moves it; here only the drawer's spots, where the cursor is.
                if (e.Key is not (Key.Enter or Key.Space) || cursor is null) return;
                if (ReferenceEquals(cursor, done)) { SetEditing(false); FocusOn(pencil); }
                else if (ReferenceEquals(cursor, reset)) { if (reset.IsEnabled) ResetLayout(); Aim(Ring()[0]); }
                else if (owners.TryGetValue(cursor, out var t)) { Move(t, false); Aim(owners.FirstOrDefault(o => o.Value.Key == t.Key).Key); }
                e.Handled = true;
            };
            card.PreviewKeyDown += keys;
            grids[edit.Key] = new EditGrid(() => { if (editing) SetEditing(false, animate: false); }, () =>
            {
                card.Closed -= closed;
                card.PreviewKeyDown -= keys;
                card.RemoveHandler(UIElement.PreviewMouseDownEvent, linger);
                card.RemoveHandler(UIElement.PreviewMouseDownEvent, down);
                card.RemoveHandler(UIElement.PreviewMouseMoveEvent, move);
                card.RemoveHandler(UIElement.PreviewMouseUpEvent, up);
                card.RemoveHandler(UIElement.PreviewMouseWheelEvent, wheel);
                EndDrag();
                if (editing) SetEditing(false, animate: false);
                SetCursor(null);
                drawer.IsOpen = false;
            });

            Rebuild();
            var outer = new Border { Child = root };
            grids[edit.Key].Root = outer;
            AutomationProperties.SetName(outer, name);
            return outer;
        }

        // A bare icon button for a card's corner control (the edit pencil): no face and no hover box, only the glyph,
        // dim at rest and in the accent color under the pointer. A gray hover box sat off center.
        private static Button SmallButton(string glyph, string tip)
        {
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(content);
            var b = new Button
            {
                Content = glyph, ToolTip = tip, Width = 22, Height = 22, Padding = new Thickness(0), FontSize = 11,
                FontFamily = new FontFamily("Segoe MDL2 Assets"), Cursor = Cursors.Hand,
                Template = new ControlTemplate(typeof(Button)) { VisualTree = bd },
            };
            b.SetResourceReference(Control.ForegroundProperty, "DimTextBrush");
            b.MouseEnter += (_, _) => b.SetResourceReference(Control.ForegroundProperty, "PrimaryBrush");
            b.MouseLeave += (_, _) => b.SetResourceReference(Control.ForegroundProperty, "DimTextBrush");
            AutomationProperties.SetName(b, tip);
            ToolTipService.SetShowOnDisabled(b, true);
            return b;
        }

        // A text link at caption size: the accent color, dim while there is nothing to do, underlined under the pointer
        // (the card drives that, since it holds the mouse). No face, no border.
        private static Button LinkButton(string text, string tip)
        {
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(content);
            var label = new TextBlock { Text = text, FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
            var b = new Button { Content = label, ToolTip = tip, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, Template = new ControlTemplate(typeof(Button)) { VisualTree = bd } };
            void Paint() => label.SetResourceReference(TextBlock.ForegroundProperty, b.IsEnabled ? "PrimaryBrush" : "DimTextBrush");
            Paint();
            b.IsEnabledChanged += (_, _) => { Paint(); if (!b.IsEnabled) label.TextDecorations = null; };
            AutomationProperties.SetName(b, tip);
            ToolTipService.SetShowOnDisabled(b, true);
            return b;
        }

        // The family's small-window close X (OverlayCloseButton with the AboutClose glyph, as the dialogs and About use):
        // the glyph alone reddens on hover, never a filled red block, which is the main window's caption treatment and
        // read wrong on a drawer floating over the app. The card drives the hover itself while it
        // holds the mouse (HotDone).
        internal static Button CloseButton(string tip)
        {
            var b = new Button { ToolTip = tip, Width = 22, Height = 22, Padding = new Thickness(0), Focusable = true };
            b.SetResourceReference(FrameworkElement.StyleProperty, "OverlayCloseButton");
            b.SetResourceReference(ContentControl.ContentProperty, "AboutCloseGlyph");
            AutomationProperties.SetName(b, tip);
            return b;
        }

        private static readonly DependencyProperty TileProperty = DependencyProperty.RegisterAttached("Tile", typeof(CardTile), typeof(CardBuilder));

        // How far along the order Alt and an arrow move a tile. The tiles run from the right in a right-to-left card, so
        // Left and Right trade places there and the tile still goes the way the arrow points.
        internal static int TileStep(Key key, int columns, FlowDirection flow)
        {
            int onward = flow == FlowDirection.RightToLeft ? -1 : 1;
            return key switch { Key.Left => -onward, Key.Right => onward, Key.Up => -columns, Key.Down => columns, _ => 0 };
        }

        // The keys that go back from a tile's flyout to the card: Escape, and the arrow that points at the card, which is
        // Right in a right-to-left card because the flyout opens on the left.
        internal static bool LeavesFlyout(Key key, FlowDirection flow) =>
            key == Key.Escape || key == (flow == FlowDirection.RightToLeft ? Key.Right : Key.Left);

        // Whether a drawer this wide fits between the card face's right edge (in the card's own units) and the side of
        // the card's monitor it opens toward: the right, or the left in a right-to-left card, whose units run the other
        // way on screen. A card not yet on screen counts as fitting.
        private static bool FitsRightOfCard(FrameworkElement card, double faceRight, double width)
        {
            if (PresentationSource.FromVisual(card) is not System.Windows.Interop.HwndSource source) return true;
            IntPtr monitor = MonitorFromWindow(source.Handle, MonitorDefaultToNearest);
            var info = new MonitorInfo { Size = System.Runtime.InteropServices.Marshal.SizeOf<MonitorInfo>() };
            if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) return true;
            Point far = card.PointToScreen(new Point(faceRight + width, 0));
            return far.X >= info.Monitor.Left && far.X <= info.Monitor.Right;
        }

        private const uint MonitorDefaultToNearest = 2;
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct ScreenRect { public int Left, Top, Right, Bottom; }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct MonitorInfo { public int Size; public ScreenRect Monitor; public ScreenRect Work; public uint Flags; }
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

        /// <summary>Test hook on an editable card's grid: press, drag and release in screen points, the card order, and
        /// edit mode on or off.</summary>
        internal sealed record EditDriver(Func<Point, bool> Press, Action<Point> Drag, Action<Point> Release, Func<List<string>> Order, Action<bool> Editing);
        internal static readonly DependencyProperty EditDriverProperty = DependencyProperty.RegisterAttached("EditDriver", typeof(EditDriver), typeof(CardBuilder));

        // On an editable card's ContextMenu: each customizable grid on it by CardEdit.Key, with how to end its editing and
        // how to take off the handlers its build put on the card, run by the next build of that grid.
        private static readonly DependencyProperty EditGridsProperty = DependencyProperty.RegisterAttached("EditGrids", typeof(Dictionary<string, EditGrid>), typeof(CardBuilder));

        private sealed record EditGrid(Action EndEditing, Action Unhook)
        {
            public FrameworkElement? Root { get; set; }
        }

        // Whether a grid still sits on the card: the app empties the card's items before filling it again.
        private static bool OnCard(DependencyObject element, ContextMenu card)
        {
            for (DependencyObject? at = element; at is not null; at = LogicalTreeHelper.GetParent(at) ?? VisualTreeHelper.GetParent(at))
                if (ReferenceEquals(at, card)) return true;
            return false;
        }

        /// <summary>
        /// The text a customizable grid saves (see CardEdit): null for the default layout, else "v2:" with the shown tile
        /// ids in order, "/" and the hidden ones. A tile the saved layout names that is not on this card right now (KillerPDF
        /// #496: Copy and Redact only show with a selection) keeps its side, and a shown one keeps its place after the tile
        /// it followed, so changing the card while it is missing never loses where the user put it.
        /// </summary>
        internal static string? SavedLayout(IReadOnlyList<string> shown, IReadOnlyList<string> hidden,
            IReadOnlyList<string> present, IReadOnlyList<string> defaultOrder, string? saved)
        {
            var savedShown = new List<string>();
            var savedHidden = new List<string>();
            if (saved is not null && saved.StartsWith("v2:", StringComparison.Ordinal))
            {
                var parts = saved[3..].Split('/');
                savedShown.AddRange(parts[0].Split(['|'], StringSplitOptions.RemoveEmptyEntries));
                if (parts.Length > 1) savedHidden.AddRange(parts[1].Split(['|'], StringSplitOptions.RemoveEmptyEntries));
            }
            else if (saved is not null && saved.StartsWith("v1:", StringComparison.Ordinal))
                savedHidden.AddRange(saved[3..].Split(['|'], StringSplitOptions.RemoveEmptyEntries));
            var onHand = new HashSet<string>(present);
            var missingHidden = savedHidden.Where(k => !onHand.Contains(k)).Distinct().ToList();
            bool missing = missingHidden.Count > 0 || savedShown.Any(k => !onHand.Contains(k));
            if (!missing && shown.SequenceEqual(defaultOrder)) return null;
            var order = shown.ToList();
            string? before = null;
            foreach (var key in savedShown)
            {
                if (onHand.Contains(key)) { if (order.Contains(key)) before = key; continue; }
                if (order.Contains(key)) continue;
                order.Insert(before is null ? 0 : order.IndexOf(before) + 1, key);
                before = key;
            }
            return "v2:" + string.Join("|", order) + "/" + string.Join("|", hidden.Concat(missingHidden));
        }

        /// <summary>True while a customizable card is in pencil edit mode, false as soon as Done or the X ends it, even
        /// though the card stays open until the next click. Apps check this to hold card shortcuts while tiles are
        /// being moved; the card's StaysOpen is not a substitute, since it stays true after editing ends.</summary>
        public static readonly DependencyProperty IsEditingProperty = DependencyProperty.RegisterAttached("IsEditing", typeof(bool), typeof(CardBuilder), new PropertyMetadata(false));
        public static bool IsEditing(DependencyObject card) => card.GetValue(IsEditingProperty) is true;

        private static readonly DependencyProperty KeyboardCursorProperty = DependencyProperty.RegisterAttached("KeyboardCursor", typeof(UIElement), typeof(CardBuilder));
        /// <summary>The drawer spot the keyboard is on while a card is being customized (Reset, a hidden tile or the
        /// X), or null while it is on the card. Keyboard focus itself stays on the card: focus in the drawer's popup
        /// would close the menu.</summary>
        public static UIElement? KeyboardCursor(DependencyObject card) => card.GetValue(KeyboardCursorProperty) as UIElement;

        // The open hand over a tile that can be picked up and the closed hand while one is held: the family's own grab
        // cursors (Resources/open_hand.cur and closed_hand.cur, the art DragCursors loads), so a card tile is grabbed
        // with the same hand as everything else that moves. A missing resource costs the hand, not the app.
        private static Cursor? grabCursor, grabbingCursor;
        internal static Cursor GrabCursor => grabCursor ??= FamilyCursor("open_hand.cur");
        internal static Cursor GrabbingCursor => grabbingCursor ??= FamilyCursor("closed_hand.cur");

        private static Cursor FamilyCursor(string file)
        {
            try
            {
                var info = Application.GetResourceStream(new Uri("pack://application:,,,/Resources/" + file, UriKind.Absolute));
                if (info?.Stream is null) return Cursors.SizeAll;
                using var stream = info.Stream;
                return new Cursor(stream);
            }
            catch { return Cursors.SizeAll; }
        }
        private static CardTile? TileOf(UIElement el) => el.GetValue(TileProperty) as CardTile;

        private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
        {
            yield return root;
            int n = root is Visual ? VisualTreeHelper.GetChildrenCount(root) : 0;
            if (n == 0) foreach (var c in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>()) foreach (var d in Descendants(c)) yield return d;
            else for (int i = 0; i < n; i++) foreach (var d in Descendants(VisualTreeHelper.GetChild(root, i))) yield return d;
        }

        /// <summary>The caption width a tile wraps at (CardQuickButton's Caption), unless one word needs more.</summary>
        public const double CaptionWidth = 80;

        /// <summary>
        /// A caption wraps between words, but a single word wider than the caption (Russian "администратора", German
        /// "Eingabeaufforderung") would break mid-word. Rather than cut it, the card's captions widen to the longest
        /// word, through the card's CardCaptionWidth resource, and the card grows by the same amount per column, so
        /// every column stays equal (the one exception to "a caption never widens the card").
        /// English cards never hit this and keep the family width.
        /// </summary>
        private static void FitLongestWord(ContextMenu card, IEnumerable<string> captions, int across)
        {
            var face = new Typeface(card.FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            double widest = 0;
            foreach (string caption in captions)
                foreach (string word in caption.Split([' ', '\u00A0'], StringSplitOptions.RemoveEmptyEntries))
                {
                    var text = new FormattedText(word, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, 11, Brushes.Black, 1.0);
                    widest = Math.Max(widest, text.WidthIncludingTrailingWhitespace);
                }
            double need = Math.Ceiling(widest) + 2;
            // A card rebuilt on each opening gets its width set again by its owner; a width that no longer matches
            // the one this left means the card starts over at the family caption width.
            double now = CaptionWidth;
            if (card.Resources["CardCaptionWidthFor"] is double left && left == card.MaxWidth && card.Resources["CardCaptionWidth"] is double kept) now = kept;
            else card.Resources["CardCaptionWidth"] = CaptionWidth;
            if (need > now && across > 0)
            {
                card.Resources["CardCaptionWidth"] = need;
                double grow = (need - now) * across;
                if (card.MaxWidth is > 0 and < double.PositiveInfinity) card.MaxWidth += grow;
                if (card.MinWidth > 0) card.MinWidth += grow;
            }
            card.Resources["CardCaptionWidthFor"] = card.MaxWidth;
        }

        private static Border Strip(ContextMenu card, string name, Panel grid, List<CardTile?> list)
        {
            foreach (var tile in list)
            {
                if (tile is null)
                {
                    // The blank end of a group's row: holds the column, takes no hover.
                    grid.Children.Add(new Border { Focusable = false });
                    continue;
                }
                // A trailing "..." on a tile reads as a cut-off caption, so tiles drop it.
                string caption = tile.Caption.TrimEnd('.', '\u2026').TrimEnd();
                string shown = (tile.Shown ?? caption).TrimEnd('.', '\u2026').TrimEnd();
                var button = new Button { Content = tile.Glyph, Tag = shown, ToolTip = tile.Hint ?? Tip(caption, tile.Keys), IsEnabled = tile.Enabled };
                AutomationProperties.SetName(button, caption);
                // The tile's second line shows these keys in brackets while shortcuts show in menus.
                if (!string.IsNullOrEmpty(tile.Keys)) AutomationProperties.SetAcceleratorKey(button, tile.Keys);
                ToolTipService.SetShowOnDisabled(button, true);
                button.SetResourceReference(FrameworkElement.StyleProperty, "CardQuickButton");
                bool on = tile.Checked == true;
                if (tile.Checked is not null) ShowTileState(button, on);
                if (tile.GlyphColor is { } glyphColor)
                    // After ShowTileState's own Loaded paint, which would otherwise put the theme's color back.
                    button.Loaded += (_, _) =>
                    {
                        if (button.Template?.FindName("Glyph", button) is TextBlock g) g.Foreground = glyphColor;
                    };
                if (tile.Drawing != IconDrawing.None) ShowDrawing(button, tile.Drawing);
                if (tile.Flyout is not null || tile.FlyoutTiles is not null)
                {
                    ContextMenu? flyout = null;
                    var rows = tile.Flyout;
                    var groups = tile.FlyoutTiles;
                    button.Click += (_, _) =>
                    {
                        flyout ??= groups is not null ? TileGridFlyout(card, button, caption, groups, rows) : TileFlyout(card, button, rows!);
                        flyout.IsOpen = true;
                    };
                    var cell = WithFlyoutChevron(button);
                    cell.SetValue(TileProperty, tile);
                    grid.Children.Add(cell);
                    continue;
                }
                if (tile.Mirror)
                    button.Loaded += (_, _) =>
                    {
                        if (button.Template?.FindName("Glyph", button) is TextBlock g)
                        {
                            g.RenderTransformOrigin = KillerPDF.Services.GradientPoint.At(0.5, 0.5);
                            g.RenderTransform = new ScaleTransform(-1, 1);
                        }
                    };
                var run = tile.Run;
                if (tile.KeepsOpen)
                    button.Click += (_, _) => { run?.Invoke(); on = !on; ShowTileState(button, on); };
                else
                    button.Click += (_, _) => { card.IsOpen = false; run?.Invoke(); };
                button.SetValue(TileProperty, tile);
                grid.Children.Add(button);
            }
            int across = grid switch
            {
                Grid g when g.ColumnDefinitions.Count > 0 => g.ColumnDefinitions.Count,
                UniformGrid u when u.Columns > 0 => u.Columns,
                _ => list.Count(t => t is not null),
            };
            // A tile grid flyout's tiles take the card's caption width, so their words count too: the card is sized
            // for them as it opens, rather than jumping wider when the flyout is first built.
            var captions = list.Where(t => t is not null)
                .SelectMany(t => new[] { t! }.Concat(t!.FlyoutTiles?.SelectMany(group => group) ?? []))
                .Select(t => (t.Shown ?? t.Caption).TrimEnd('.', '…').TrimEnd());
            FitLongestWord(card, captions, across);
            var strip = new Border { Padding = new Thickness(0), Child = grid };
            strip.SetResourceReference(Border.BorderBrushProperty, "MenuBorderBrush");
            AutomationProperties.SetName(strip, name);
            return strip;
        }

        // The drawing stands in the glyph's place in the tile, and takes whatever color the glyph has at the time: the theme's,
        // the one under the pointer, a checked tile's or the tile's own.
        private static void ShowDrawing(Button button, IconDrawing drawing) => button.Loaded += (_, _) =>
        {
            if (button.Template?.FindName("Glyph", button) is not TextBlock glyph || VisualTreeHelper.GetParent(glyph) is not Panel place
                || place.Children.OfType<DrawnIcon>().Any()) return;
            var icon = new DrawnIcon(drawing) { HorizontalAlignment = HorizontalAlignment.Center };
            icon.SetBinding(Border.BorderBrushProperty, new Binding(nameof(TextBlock.Foreground)) { Source = glyph });
            place.Children.Insert(place.Children.IndexOf(glyph), icon);
            glyph.Visibility = Visibility.Collapsed;
        };

        // An on/off tile is filled with the selected-row color while it is on (the template paints its Background).
        // Most themes make that color a faint wash, so the glyph and caption keep their colors. A theme that makes
        // it a solid fill states TileCheckedTextBrush (98SE: white on its navy), and the glyph, caption and
        // shortcut take it while the tile is on, or they would sit dark on dark. Public so an app that repaints an
        // open card's tiles in place shows them the same way.
        public static void ShowTileState(Button button, bool on)
        {
            if (on) button.SetResourceReference(Control.BackgroundProperty, "RowSelectedBrush");
            else button.ClearValue(Control.BackgroundProperty);
            bool stated = on && button.TryFindResource("TileCheckedTextBrush") is Brush;
            // A theme that derives the selected-row color from its accent (Light) also makes it a solid fill without
            // stating a text color, so any part that no longer reads on an opaque fill (4.5:1 for text, 3:1 for the
            // glyph) takes black or white, whichever reads better. Parts that already read keep their colors.
            // An opaque gradient (Blood's peach) reads as the average of its stops.
            var fill = !on || stated ? null : button.TryFindResource("RowSelectedBrush") switch
            {
                SolidColorBrush { Color.A: 255 } solid => solid.Color,
                GradientBrush { GradientStops.Count: > 0 } gradient when gradient.GradientStops.All(s => s.Color.A == 255) => Color.FromRgb(
                    (byte)gradient.GradientStops.Average(s => s.Color.R), (byte)gradient.GradientStops.Average(s => s.Color.G),
                    (byte)gradient.GradientStops.Average(s => s.Color.B)),
                _ => (Color?)null,
            };
            static double Luminance(Color c)
            {
                static double Channel(byte v) { double x = v / 255.0; return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
                return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
            }
            static double Contrast(Color a, Color b)
            {
                double la = Luminance(a), lb = Luminance(b);
                return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
            }
            void Paint()
            {
                foreach (string part in new[] { "Glyph", "Caption", "Shortcut" })
                {
                    if (button.Template?.FindName(part, button) is not TextBlock text) continue;
                    if (stated) { text.SetResourceReference(TextBlock.ForegroundProperty, "TileCheckedTextBrush"); continue; }
                    text.ClearValue(TextBlock.ForegroundProperty);
                    if (fill is not { } back || text.Foreground is not SolidColorBrush { } current) continue;
                    if (Contrast(current.Color, back) >= (part == "Glyph" ? 3.0 : 4.5)) continue;
                    text.Foreground = Contrast(Colors.White, back) >= Contrast(Colors.Black, back) ? Brushes.White : Brushes.Black;
                }
            }
            button.ApplyTemplate();
            if (button.Template?.FindName("Glyph", button) is TextBlock) { Paint(); return; }
            // Not templated yet (a tile built before its card is in the tree): paint once it loads.
            void Once(object? sender, RoutedEventArgs e) { button.Loaded -= Once; Paint(); }
            button.Loaded += Once;
        }

        // The quick-button template draws its content as one glyph, so the chevron is laid over the tile beside the
        // icon and lets clicks through to it.
        private static Grid WithFlyoutChevron(Button button)
        {
            var chevron = new TextBlock
            {
                FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 8, IsHitTestVisible = false,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(30, 12, 0, 0)
            };
            // It points the way the flyout opens, which is left in a right-to-left card.
#if NET48 || WINDOWS
            var arrow = new Style(typeof(TextBlock));
            arrow.Setters.Add(new Setter(TextBlock.TextProperty, char.ConvertFromUtf32(0xE76C)));
            var mirrored = new Trigger { Property = FrameworkElement.FlowDirectionProperty, Value = FlowDirection.RightToLeft };
            mirrored.Setters.Add(new Setter(TextBlock.TextProperty, char.ConvertFromUtf32(0xE76B)));
            arrow.Triggers.Add(mirrored);
            chevron.Style = arrow;
#else
            void Point() => chevron.Text = char.ConvertFromUtf32(chevron.FlowDirection == FlowDirection.RightToLeft ? 0xE76B : 0xE76C);
            chevron.PropertyChanged += (_, e) => { if (e.Property == FrameworkElement.FlowDirectionProperty) Point(); };
            Point();
#endif
            // The chevron takes the tile's own foreground, so it is as bright as the label and dims with it.
            chevron.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding(nameof(Control.Foreground)) { Source = button });
            var cell = new Grid();
            cell.Children.Add(button);
            cell.Children.Add(chevron);
            return cell;
        }

        // The rows a flyout tile opens, beside the tile, on the plain menu style. Picking a row closes the card as
        // well; Escape, Left or a click back on the card returns to the card, and a click anywhere else closes both.
        private static ContextMenu TileFlyout(ContextMenu card, Button tile, IList<object> rows)
        {
            var flyout = new ContextMenu();
            if (card.TryFindResource(typeof(ContextMenu)) is Style style) flyout.Style = style;
            TextOptions.SetTextFormattingMode(flyout, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(flyout, TextRenderingMode.Grayscale);
            foreach (object row in rows.ToList())
            {
                if (row is FrameworkElement { Parent: ItemsControl owner } fe) owner.Items.Remove(fe);
                flyout.Items.Add(row);
            }
            flyout.PlacementTarget = tile;
            flyout.Placement = PlacementMode.Right;
            bool picked = false, byKeyboard = false;
            flyout.AddHandler(MenuItem.ClickEvent, new RoutedEventHandler((_, e) =>
            {
                if (e.OriginalSource is not MenuItem { HasItems: false, StaysOpenOnClick: false }) return;
                picked = true;
                card.IsOpen = false;
            }));
            flyout.PreviewKeyDown += (_, e) => byKeyboard = LeavesFlyout(e.Key, flyout.FlowDirection);
            flyout.Opened += (_, _) =>
            {
                picked = byKeyboard = false;
                if (InputManager.Current.MostRecentInputDevice is KeyboardDevice
                    && flyout.Items.OfType<MenuItem>().FirstOrDefault(item => item.IsEnabled) is { } first)
                    first.Dispatcher.BeginInvoke(DispatcherPriority.Input, () => first.Focus());
            };
            flyout.Closed += (_, _) =>
            {
                if (picked || !card.IsOpen) return;
                // A popup closes a beat after IsOpen drops. A tile clicked while this flyout was open has opened its own
                // flyout by now, which holds the mouse; taking it back for the card would snap that one shut.
                if (Mouse.Captured is { } holder && !ReferenceEquals(holder, card)) return;
                if (!byKeyboard && card.InputHitTest(Mouse.GetPosition(card)) is null) { card.IsOpen = false; return; }
                Mouse.Capture(card, CaptureMode.SubTree);
                if (byKeyboard) tile.Focus();
            };
            return flyout;
        }

        // The tiles a FlyoutTiles tile opens: a small card beside the tile, on the card's own style and width, so its
        // tiles are the card's size. A tile there closes the card it came from, which closes this flyout with it, and
        // then acts. Escape, Left or a click back on the card returns to the card; a click anywhere else closes both.
        private static ContextMenu TileGridFlyout(ContextMenu card, Button tile, string name, IReadOnlyList<IReadOnlyList<CardTile>> groups,
            IList<object>? rows = null)
        {
            var flyout = new ContextMenu();
            if (card.Style is { } style) flyout.Style = style;
            else flyout.SetResourceReference(FrameworkElement.StyleProperty, "CardMenu");
            TextOptions.SetTextFormattingMode(flyout, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(flyout, TextRenderingMode.Grayscale);
            var lists = groups.Select(g => g.ToList()).Where(g => g.Count > 0).ToList();
            // The tiles close the card, not the flyout, so picking one ends the whole menu. Four tiles are two rows of
            // two, never three and a lone one beside two empty spots. One or two tiles narrow the flyout
            // to their own width instead of leaving empty cells beside them.
            int count = lists.Sum(l => l.Count);
            int columns = count == RowOfFour ? 2 : Math.Max(1, Math.Min(count, CardColumns));
            var strip = GroupGrid(card, name, lists, columns).Strip;
            // Rows the tile carries as well sit above the tiles as a plain list; picking one ends the menu like a tile.
            foreach (object row in rows?.ToList() ?? [])
            {
                if (row is FrameworkElement { Parent: ItemsControl owner } fe) owner.Items.Remove(fe);
                flyout.Items.Add(row);
            }
            flyout.AddHandler(MenuItem.ClickEvent, new RoutedEventHandler((_, e) =>
            {
                if (e.OriginalSource is MenuItem { HasItems: false, StaysOpenOnClick: false } and not CardSlotItem) card.IsOpen = false;
            }));
            flyout.Items.Add(Slot(strip, new Thickness(0)));
            AutomationProperties.SetName(flyout, name);
            flyout.PlacementTarget = tile;
            flyout.Placement = PlacementMode.Right;
            card.Closed += (_, _) => flyout.IsOpen = false;
            bool byKeyboard = false;
            flyout.PreviewKeyDown += (_, e) =>
            {
                byKeyboard = LeavesFlyout(e.Key, flyout.FlowDirection);
                if (byKeyboard) { flyout.IsOpen = false; e.Handled = true; }
            };
            flyout.Opened += (_, _) =>
            {
                byKeyboard = false;
                // Tiles exactly as wide as the card's: three across is the card's width, two across is two tiles of it.
                if (card.ActualWidth > 0)
                {
                    int across = card.Resources["CardColumnsShown"] is int shown ? shown : CardColumns;
                    double width = columns == across ? card.ActualWidth : (card.ActualWidth - 44) / across * columns + 44;
                    // A long row (a URL) widens the flyout instead of being cut off.
                    // The CardMenu style's 280px floor would hold a two-across flyout at the card's width, so the floor
                    // drops to the flyout's own width too.
                    if (rows is { Count: > 0 }) flyout.MinWidth = width;
                    else flyout.MinWidth = flyout.Width = width;
                }
                if (InputManager.Current.MostRecentInputDevice is KeyboardDevice)
                    flyout.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
                        Descendants(strip).OfType<Button>().FirstOrDefault(b => b.IsEnabled)?.Focus());
            };
            flyout.Closed += (_, _) =>
            {
                if (!card.IsOpen) return;
                // Another tile's flyout may already hold the mouse (see TileFlyout).
                if (Mouse.Captured is { } holder && !ReferenceEquals(holder, card)) return;
                if (!byKeyboard && card.InputHitTest(Mouse.GetPosition(card)) is null) { card.IsOpen = false; return; }
                Mouse.Capture(card, CaptureMode.SubTree);
                if (byKeyboard) tile.Focus();
            };
            return flyout;
        }

        /// <summary>Whether this item is the last thing on its card.</summary>
        internal static bool EndsCard(MenuItem item)
        {
            if (ItemsControl.ItemsControlFromItemContainer(item) is not { } owner) owner = item.Parent as ItemsControl;
            return owner == null || owner.Items.IndexOf(item) == owner.Items.Count - 1;
        }

        /// <summary>A labeled row of independent on/off chips (CardToggle).</summary>
        public static MenuItem ToggleRow(string label, IEnumerable<CardChoice> choices)
        {
            var wrap = new WrapPanel();
            foreach (var c in choices)
            {
                var t = new ToggleButton { Content = c.Text, IsChecked = c.On, IsEnabled = c.Enabled, ToolTip = Tip(c.Tip, c.Gesture), Margin = new Thickness(0, 2, 6, 2) };
                t.SetResourceReference(FrameworkElement.StyleProperty, "CardToggle");
                AutomationProperties.SetName(t, c.Tip);
                ToolTipService.SetShowOnDisabled(t, true);
                if (!string.IsNullOrEmpty(c.Gesture)) AutomationProperties.SetAcceleratorKey(t, c.Gesture);
                var run = c.Run;
                t.Click += (_, _) => { Close(t); run(); };
                wrap.Children.Add(t);
            }
            return Labeled(label, wrap);
        }

        /// <summary>A labeled segmented toggle (CardSegment): one choice of several. A click on
        /// the choice that is already on just closes the card.</summary>
        public static MenuItem SegmentRow(string label, IEnumerable<CardChoice> choices)
        {
            var group = "CardSeg" + Guid.NewGuid().ToString("N");
            var stack = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var c in choices)
            {
                var r = new RadioButton { Content = c.Text, GroupName = group, IsChecked = c.On, IsEnabled = c.Enabled, ToolTip = Tip(c.Tip, c.Gesture) };
                r.SetResourceReference(FrameworkElement.StyleProperty, "CardSegment");
                AutomationProperties.SetName(r, c.Tip);
                ToolTipService.SetShowOnDisabled(r, true);
                if (!string.IsNullOrEmpty(c.Gesture)) AutomationProperties.SetAcceleratorKey(r, c.Gesture);
                var run = c.Run;
                bool was = c.On;
                r.Click += (_, _) => { Close(r); if (!was) run(); };
                stack.Children.Add(r);
            }
            var track = new Border { HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(2), Child = stack };
            track.SetResourceReference(Border.BackgroundProperty, "MenuHoverBrush");
            track.SetResourceReference(Border.CornerRadiusProperty, "ControlCornerRadius");
            return Labeled(label, track);
        }

        /// <summary>A labeled row holding any control, its label on the card's label column.</summary>
        public static MenuItem Labeled(string label, UIElement content)
        {
            var dock = new DockPanel();
            var l = new TextBlock { Text = label };
            l.SetResourceReference(FrameworkElement.StyleProperty, "CardLabel");
            DockPanel.SetDock(l, Dock.Left);
            dock.Children.Add(l);
            dock.Children.Add(content);
            var slot = Slot(dock);
            slot.Padding = new Thickness(8, 4, 4, 4);   // the icon column (Controls.xaml CardLabel)
            AutomationProperties.SetName(slot, label);
            return slot;
        }

        /// <summary>An ordinary card row: header, shortcut, optional icon glyph.</summary>
        public static MenuItem Row(string header, string? gesture, string? glyph, Action run, bool enabled = true)
        {
            var item = new MenuItem { Header = header, IsEnabled = enabled };
            if (!string.IsNullOrEmpty(gesture)) item.InputGestureText = gesture;
            if (!string.IsNullOrEmpty(glyph)) item.Icon = glyph;
            item.Click += (_, _) => run();
            return item;
        }

        /// <summary>Opens a pointer card or a keyboard card at a position in its target.</summary>
        public static void Open(ContextMenu menu, FrameworkElement target, bool keyboard, Rect keyboardPosition)
        {
            menu.PlacementTarget = target;
            menu.Placement = keyboard ? PlacementMode.RelativePoint : PlacementMode.MousePoint;
            if (keyboard)
            {
                menu.PlacementRectangle = keyboardPosition;
                bool dismissed = false;
                void Opened(object sender, RoutedEventArgs args)
                {
                    menu.Opened -= Opened;
                    menu.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
                    {
                        if (dismissed || !menu.IsOpen) return;
                        var first = menu.Items.OfType<MenuItem>()
                            .SelectMany(item => Elements(item.Header as DependencyObject))
                            .OfType<Control>().FirstOrDefault(control => control.IsEnabled && control.IsVisible && control.Focusable);
                        if (first != null) first.Focus();
                        else menu.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
                    }));
                }
                void Closed(object sender, RoutedEventArgs args)
                {
                    dismissed = true;
                    menu.Opened -= Opened;
                    menu.Closed -= Closed;
                    // A card action may already have opened a dialog. Restore focus only when
                    // it is still in the dismissed card, or no element has taken it.
                    if (Keyboard.FocusedElement is not DependencyObject focused ||
                        ReferenceEquals(focused, menu) || menu.IsAncestorOf(focused)) target.Focus();
                }
                menu.Opened += Opened;
                menu.Closed += Closed;
            }
            menu.IsOpen = true;
        }

        private static IEnumerable<DependencyObject> Elements(DependencyObject? root)
        {
            if (root == null) yield break;
            yield return root;
            foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
                foreach (var element in Elements(child)) yield return element;
        }

        /// <summary>Closes the card that holds this element.</summary>
        public static void Close(DependencyObject from)
        {
            for (DependencyObject? d = from; d != null; d = LogicalTreeHelper.GetParent(d) ?? (d is Visual ? VisualTreeHelper.GetParent(d) : null))
                if (d is ContextMenu menu) { menu.IsOpen = false; return; }
        }

        private static MenuItem Slot(object header)
        {
            var slot = new CardSlotItem { Header = header };
            slot.SetResourceReference(FrameworkElement.StyleProperty, "CardSlot");
            return slot;
        }

        // A header, quick strip or labeled row holds controls of its own, so it is a group to
        // assistive technology and not one more menu item to arrow through.
        private sealed class CardSlotItem : MenuItem
        {
            protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new Peer(this);

            private sealed class Peer : System.Windows.Automation.Peers.MenuItemAutomationPeer
            {
                public Peer(MenuItem owner) : base(owner) { }
                protected override System.Windows.Automation.Peers.AutomationControlType GetAutomationControlTypeCore() =>
                    System.Windows.Automation.Peers.AutomationControlType.Group;
                protected override string GetClassNameCore() => "CardSlot";
            }
        }
    }
}
