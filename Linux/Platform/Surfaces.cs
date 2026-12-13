// The controls whose Windows versions are mostly UI Automation or pixel shaders.
using KillerPDF.Services;

namespace KillerPDF.Controls
{
    /// <summary>What the reading surface needs from the viewer that shows the document.</summary>
    internal interface IDocumentReadingSource
    {
        int PageCount { get; }
        int CurrentPage { get; }
        object Version { get; }
        PageReadingText PageText(int page);
        IReadOnlyList<Rect> ScreenRects(int page, int startCaret, int endCaret);
        (int Page, int Caret)? CaretFromScreenPoint(Point point);
        IReadOnlyList<(int Page, int Start, int End)> VisibleCaretRanges();
        void Select(int startPage, int startCaret, int endPage, int endCaret);
        (int StartPage, int StartCaret, int EndPage, int EndCaret)? Selection { get; }
        void ScrollToPage(int page);
        void ScrollToCaret(int page, int caret, bool? alignToTop = null) => ScrollToPage(page);
        event Action? TextChanged;
        event Action? SelectionChanged;
    }

    /// <summary>The border around the document's pages. Reading it aloud and from the keyboard is not ported yet.</summary>
    internal sealed class DocumentSurface : Border
    {
        public DocumentSurface() => Focusable = true;
        internal IDocumentReadingSource? Source { get; set; }
    }

    /// <summary>A highlighter mark as a translucent shape. The multiplied look of the Windows build is not ported yet.</summary>
    internal static class HighlighterLook
    {
        internal sealed record Dark(bool Inverted, IReadOnlyList<Rect> Kept) { internal static readonly Dark Off = new(false, []); }

        internal static Avalonia.Controls.Control Build(Canvas canvas, Rect bounds, Geometry? carved, Color color, Dark dark)
        {
            if (carved != null)
                return new Avalonia.Controls.Shapes.Path { Fill = new SolidColorBrush(color), Data = carved, IsHitTestVisible = false };
            var mark = new Avalonia.Controls.Shapes.Rectangle { Fill = new SolidColorBrush(color), Width = bounds.Width, Height = bounds.Height, IsHitTestVisible = false };
            Avalonia.Controls.Canvas.SetLeft(mark, bounds.X);
            Avalonia.Controls.Canvas.SetTop(mark, bounds.Y);
            return mark;
        }
        internal static void Refresh(Canvas canvas, Dark dark) { }
        internal static void Refresh(Canvas canvas, Func<Dark>? dark = null) { }

        internal static Rect KeptOnPage(double left, double top, double right, double bottom, int rotation) =>
            (((rotation % 360) + 360) % 360) switch
            {
                90 => new Rect(1 - bottom, left, bottom - top, right - left),
                180 => new Rect(1 - right, 1 - bottom, right - left, bottom - top),
                270 => new Rect(top, 1 - right, bottom - top, right - left),
                _ => new Rect(left, top, right - left, bottom - top),
            };
    }
}

namespace KillerPDF.Shell
{
    /// <summary>What the viewer reads off the window's class itself.</summary>
    public sealed partial class MainWindow
    {
        internal const double ZoomMin = 0.05, ZoomMax = 5.0, ZoomStep = 0.15;
        /// <summary>Scaling the whole app is not ported yet.</summary>
        internal double AppScale => 1;
        internal static List<string> SystemFontNames => field ??=
            [.. Avalonia.Media.FontManager.Current.SystemFonts.Select(f => f.Name).Distinct().Order(StringComparer.CurrentCultureIgnoreCase)];
        internal static void ReleaseUnreferencedTemps(IReadOnlyCollection<string> candidates)
        {
            foreach (string path in candidates)
                try { System.IO.File.Delete(path); } catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { }
        }
    }
}
