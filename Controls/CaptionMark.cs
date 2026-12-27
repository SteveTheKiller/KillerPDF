using System;
using System.Linq;

namespace KillerPDF.Controls
{
    /// <summary>
    /// The X and the maximize box of the 98SE theme's window buttons. The X is the kit's (RetroCaption). The box keeps its size
    /// and its bar, which is as thick as the minimize mark beside it, and its other sides are one pixel up to 200%.
    /// </summary>
    public sealed class CaptionMark : CrispMark
    {
        /// <summary>The maximize box instead of the X.</summary>
        public bool IsBox { get; set; }

        private static int Whole(double value) => (int)Math.Floor(value + 0.5);

        protected override void Draw(Bar bar, double middleX, double middleY, double scale)
        {
            if (IsBox)
            {
                int line = RetroCaption.Line(scale), top = Whole(2 * scale), wide = Whole(11 * scale), high = Whole(10 * scale);
                double x = Math.Round(middleX - wide / 2.0), y = Math.Round(middleY - high / 2.0);
                bar(x, y, wide, top);
                bar(x, y + top, line, high - top);
                bar(x + wide - line, y + top, line, high - top);
                bar(x + line, y + high - line, wide - 2 * line, line);
                return;
            }
            var parts = RetroCaption.Mark('\uE8BB', Whole(20 * scale), Whole(18 * scale), scale);
            int left = parts.Min(p => p.Left), above = parts.Min(p => p.Top);
            double atX = Math.Round(middleX - (parts.Max(p => p.Right) - left) / 2.0) - left;
            double atY = Math.Round(middleY - (parts.Max(p => p.Bottom) - above) / 2.0) - above;
            foreach (var (l, t, r, b) in parts) bar(atX + l, atY + t, r - l, b - t);
        }
    }
}
