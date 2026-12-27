using System.Globalization;
using System.Windows;
using System.Windows.Input;

namespace KillerPDF.Services
{
    /// <summary>
    /// Which way the interface reads. A language Windows writes right to left (Arabic, Hebrew, Persian,
    /// Urdu, and any later one) turns every window, menu and tooltip around; the rest stay left to right.
    /// Taken from the culture, not a list of codes, so a new right-to-left language needs only its
    /// strings file. Content that has its own direction, such as a document page, sets LeftToRight on
    /// its own host so it lays out the way it was written. Wiring: LayoutDirection.Wiring.cs.
    /// </summary>
    internal static partial class LayoutDirection
    {
        internal static FlowDirection For(CultureInfo culture) =>
            culture.TextInfo.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

        /// <summary>The window corner the resize grip drags, as a hit-test code for WM_NCLBUTTONDOWN. The grip mirrors
        /// with the window into the bottom-left corner of a right-to-left window, and Windows' own right-to-left
        /// windows size from that corner too: HTBOTTOMLEFT (16) there, HTBOTTOMRIGHT (17) otherwise.</summary>
        internal static int GripHitTest(FlowDirection direction) => direction == FlowDirection.RightToLeft ? 16 : 17;

        /// <summary>A hit-test code worked out from a pointer position inside the window's own layout, turned into the
        /// screen side Windows sizes. In a right-to-left window the layout's left edge is on screen at the right, so
        /// left and right swap (HTLEFT 10 and HTRIGHT 11, HTTOPLEFT 13 and HTTOPRIGHT 14, HTBOTTOMLEFT 16 and
        /// HTBOTTOMRIGHT 17); top, bottom and everything else stay as they are.</summary>
        internal static int MirrorHit(int hit, FlowDirection direction)
        {
            if (direction != FlowDirection.RightToLeft) return hit;
            return hit switch
            {
                10 => 11, 11 => 10,
                13 => 14, 14 => 13,
                16 => 17, 17 => 16,
                _ => hit,
            };
        }

        /// <summary>The diagonal cursor over the resize grip. WPF mirrors the grip but not its cursor.</summary>
        internal static Cursor GripCursor(FlowDirection direction) =>
            direction == FlowDirection.RightToLeft ? Cursors.SizeNESW : Cursors.SizeNWSE;
    }
}
