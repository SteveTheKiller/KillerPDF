using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace KillerFamily.Windowing
{
    /// <summary>
    /// The one way a title bar grows with the app size: the icon, the name, everything that rides in the bar and the window's
    /// buttons, as one piece, in every theme. At 100% nothing is touched. In 98SE the buttons fill the bar at every size
    /// (TitleTabs.ClassicButton). Footer does the same for the footer.
    /// </summary>
    /// <remarks>
    /// Call Grow when the app size, the theme or the display's scale changes, once the window is loaded, and when what is in
    /// the bar changes its height:
    ///   double bar = TitleBarSize.Grow(TitleBarParts, tall, _appScale, classic);
    /// Then give the bar's row that height, and take it for WindowChrome's CaptionHeight, which counts from the window's own
    /// frame. The parts are laid out in the bar's own units: divide a width on the screen by TitleTabs.BarScale to compare the two.
    /// A bar whose parts sit in several grids passes the others too. Nothing that Grow scales may have a LayoutTransform of
    /// its own or stand inside something the app scales.
    /// The footer goes the same way, at the same moments:
    ///   FooterRow.Height = new GridLength(TitleBarSize.Footer(24, _appScale, FooterParts, FooterGrip));
    /// with every text, link, button and line of the footer in FooterParts and the resize grip in a grid over it. The footer's
    /// ground, its grain and the card's shadow stay outside. Whatever is kept clear of the footer follows the height too.
    /// </remarks>
    public static class TitleBarSize
    {
        private const string Bar = "TitleBarHeight", ButtonHeight = "CaptionButtonHeight", ButtonWidth = "CaptionButtonWidth";

        /// <param name="parts">The grid with everything that is in the bar.</param>
        /// <param name="tall">The bar's height at 100%: the theme's TitleBarHeight, or in 98SE the height its tabs need (TitleTabs.ClassicBar).</param>
        /// <param name="others">More grids with parts of the bar, where one can't hold them all.</param>
        /// <returns>The bar's height in the window, a whole number of pixels off 100%.</returns>
        public static double Grow(Grid parts, double tall, double appSize, bool classic, params Grid[] others)
        {
            double scale = TitleTabs.BarScale(appSize, classic), display = VisualTreeHelper.GetDpi(parts).DpiScaleY;
            // 98SE's tabs are a whole number of units tall, so its bar never loses part of one.
            double pixels = tall * scale * display, height = scale == 1 ? tall : (classic ? Math.Ceiling(pixels - 0.01) : Math.Round(pixels)) / display;
            Fit(parts, height / scale, scale, display, classic);
            foreach (var other in others) Fit(other, height / scale, scale, display, classic);
            return height;
        }

        /// <summary>Grows the footer with the app size: its texts, links, dividers, sunken cells and grip, in every theme.</summary>
        /// <param name="tall">The footer's height at 100%, the theme's FooterHeight.</param>
        /// <param name="parts">The grids with everything that is in the footer.</param>
        /// <returns>The footer's height in the window, a whole number of pixels off 100%.</returns>
        public static double Footer(double tall, double appSize, params Grid[] parts)
        {
            double scale = TitleTabs.BarScale(appSize, false), display = parts.Length > 0 ? VisualTreeHelper.GetDpi(parts[0]).DpiScaleY : 1;
            foreach (var grid in parts) Scale(grid, scale);
            return scale == 1 ? tall : Math.Round(tall * scale * display) / display;
        }

        private static void Scale(Grid parts, double scale)
        {
            if ((parts.LayoutTransform is ScaleTransform now ? now.ScaleX : 1) != scale)
            {
                parts.LayoutTransform = scale == 1 ? Transform.Identity : new ScaleTransform(scale, scale);
                // Rounding counts in the bar's own units, which aren't pixels off 100%, and letters are smooth there, as in the page.
                if (scale == 1)
                {
                    parts.ClearValue(FrameworkElement.UseLayoutRoundingProperty);
                    parts.ClearValue(TextOptions.TextFormattingModeProperty);
                }
                else
                {
                    parts.UseLayoutRounding = false;
                    TextOptions.SetTextFormattingMode(parts, TextFormattingMode.Ideal);
                }
#if !(NET48 || WINDOWS)
                // Avalonia measures nothing again when rounding goes or comes back. A name laid out at another app size kept its
                // fraction of a pixel at 100%, and moved everything beside it off the pixels.
                foreach (var part in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(parts)) (part as Avalonia.Layout.Layoutable)?.InvalidateMeasure();
#endif
            }
        }

        private static void Fit(Grid parts, double bar, double scale, double display, bool classic)
        {
            Scale(parts, scale);
            // The sizes are the bar's own, so the close buttons of the cards over the page keep the theme's.
            var own = parts.Resources;
            if (!classic)
            {
                foreach (string key in new[] { Bar, ButtonHeight, ButtonWidth }) own.Remove(key);
                return;
            }
            var (width, height) = TitleTabs.ClassicButton(bar, scale * display);
            Set(Bar, bar);
            Set(ButtonHeight, height);
            Set(ButtonWidth, width);

            void Set(string key, double value)
            {
                if (!(own[key] is double was && was == value)) own[key] = value;
            }
        }
    }
}
