// The controls whose Windows versions are mostly UI Automation or pixel shaders.
using KillerPDF.Services;

namespace KillerPDF.Controls
{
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
        /// <summary>The film grain a dialog takes from its window.</summary>
        internal IImage? GrainTextureSource => (this.TryFindResource("GrainBrushShared") as Avalonia.Media.IImageBrush)?.Source as IImage;
    }
}
