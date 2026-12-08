using System.Globalization;
using System.Windows;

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
    }
}
