using System;
using System.Windows.Media;

namespace KillerPDF.Services
{
    /// <summary>WCAG contrast arithmetic for theme colors that are derived rather than stated.</summary>
    internal static class ColorContrast
    {
        /// <summary>The color moved toward white or black, whichever the background calls for,
        /// by the smallest step that reads at <paramref name="ratio"/> on <paramref name="background"/>.</summary>
        internal static Color ReadableOn(Color color, Color background, double ratio)
        {
            if (Contrast(color, background) >= ratio) return color;
            Color toward = Luminance(background) < 0.5 ? Colors.White : Colors.Black;
            for (double t = 0.05; t < 1; t += 0.05)
            {
                Color c = Mix(color, toward, t);
                if (Contrast(c, background) >= ratio) return c;
            }
            Color other = toward == Colors.White ? Colors.Black : Colors.White;
            return Contrast(toward, background) >= Contrast(other, background) ? toward : other;
        }

        /// <summary>
        /// Text for the options that sit on the menu hover fill without being picked, such as a card segment's other
        /// choices. The accent marks only the picked option, so this is the plain menu text color, moved only as far
        /// as the fill needs to read at 4.5:1. A theme with a solid caption-style highlight (98SE) takes its own
        /// highlight text, as its hovered menu rows do.
        /// </summary>
        internal static Brush MenuTrackText(System.Windows.ResourceDictionary theme)
        {
            if (theme.Contains("UseDialogCaption") && theme["UseDialogCaption"] is true
                || theme["MenuTextBrush"] is not SolidColorBrush text
                || theme["MenuHoverBrush"] is not SolidColorBrush fill)
                return theme["ComboHighlightTextBrush"] as Brush ?? Brushes.White;
            var brush = new SolidColorBrush(ReadableOn(text.Color, fill.Color, 4.5));
            brush.Freeze();
            return brush;
        }

        // Everything a gray button stands on: the window and the dialogs, the bars, cards, panes, flyouts
        // and menus, About's panel and the file picker. The ones a theme leaves out follow one of these.
        private static readonly string[] ButtonSurfaces =
        {
            "BackgroundBrush", "TitleBarBrush", "FooterBackgroundBrush", "SurfaceBrush", "PaneBrush", "ContentPaneBrush",
            "MenuBackgroundBrush", "AboutPanelBrush", "FileDialogPaneBrush",
        };

        /// <summary>A gray button's fill: the pane color made lighter than the lightest of those surfaces by the 8 steps
        /// KillerUI's tests/ButtonFill asks for. A gradient counts with its lightest stop.</summary>
        internal static Brush ButtonFace(System.Windows.ResourceDictionary theme)
        {
            if (theme["PaneBrush"] is not SolidColorBrush pane) return Brushes.Transparent;
            double lightest = 0;
            foreach (string key in ButtonSurfaces)
            {
                object? surface = theme.Contains(key) ? theme[key] : null;
                if (surface is SolidColorBrush solid && solid.Color.A == 255)
                    lightest = Math.Max(lightest, Lightness(solid.Color));
                else if (surface is GradientBrush gradient)
                    foreach (GradientStop stop in gradient.GradientStops)
                        lightest = Math.Max(lightest, Lightness(stop.Color));
            }
            var fill = new SolidColorBrush(Lighter(pane.Color, lightest + 8));
            fill.Freeze();
            return fill;
        }

        /// <summary>A gray button's hovered fill: the theme's own hover, made lighter where a dark theme's would not be
        /// lighter than the button itself, and never so light that the words on it can't be read.</summary>
        internal static object? ButtonHover(System.Windows.ResourceDictionary theme, string source)
        {
            object? hover = theme.Contains(source) ? theme[source] : null;
            if (hover is not SolidColorBrush wash || theme["ChipFaceBrush"] is not SolidColorBrush face
                || theme["TextBrush"] is not SolidColorBrush text) return hover;
            double rest = Lightness(face.Color);
            if (rest > 50 || Lightness(wash.Color) >= rest + HoverSteps) return hover;
            for (double more = HoverSteps; more > 0; more -= 0.1)
            {
                var fill = new SolidColorBrush(Lighter(wash.Color, rest + more));
                fill.Freeze();
                if (Contrast(text.Color, fill.Color) >= 4.5) return fill;
            }
            return face;
        }

        // How far a hovered fill is from the one at rest. KillerUI's tests/ButtonHover asks for 6.
        private const double HoverSteps = 6.2;

        /// <summary>The hovered fill of a button without a face of its own, on a toolbar or a title bar: the theme's own
        /// hover, or the gray button's face where that hover can't be told from what the button lies on.</summary>
        internal static object? ToolHover(System.Windows.ResourceDictionary theme)
        {
            object? hover = theme.Contains("SurfaceHoverBrush") ? theme["SurfaceHoverBrush"] : null;
            if (hover is not SolidColorBrush wash) return hover;
            double own = Lightness(wash.Color);
            foreach (string key in new[] { "BackgroundBrush", "TitleBarBrush", "FooterBackgroundBrush", "SurfaceBrush", "PaneBrush", "ContentPaneBrush", "MenuBackgroundBrush" })
            {
                object? surface = theme.Contains(key) ? theme[key] : null;
                if (surface is SolidColorBrush solid && solid.Color.A == 255 && Math.Abs(own - Lightness(solid.Color)) < HoverSteps)
                    return theme["ChipFaceBrush"];
                if (surface is GradientBrush gradient)
                    foreach (GradientStop stop in gradient.GradientStops)
                        if (Math.Abs(own - Lightness(stop.Color)) < HoverSteps) return theme["ChipFaceBrush"];
            }
            return hover;
        }

        private static Color[] ColorsOf(object? brush) => brush switch
        {
            SolidColorBrush solid => new[] { solid.Color },
            GradientBrush gradient => System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(gradient.GradientStops, stop => stop.Color)),
            _ => new Color[0],
        };

        /// <summary>The words on a toggle that is on: the accent's own text color, moved only as far as it takes to read
        /// on the middle of the accent fill.</summary>
        internal static Brush ToggleOnText(System.Windows.ResourceDictionary theme)
        {
            Color[] fills = ColorsOf(theme["PrimaryFillBrush"]);
            if (theme["OnPrimaryBrush"] is not SolidColorBrush text || fills.Length == 0) return Brushes.White;
            return Frozen(ReadableOn(text.Color, Mix(fills[0], fills[fills.Length - 1], 0.5), 4.5));
        }

        /// <summary>What lies over an accent fill while its button is hovered: as little white as shows, or black where the
        /// accent is too light for white to show or white would make the words hard to read.</summary>
        internal static Brush AccentHoverTint(System.Windows.ResourceDictionary theme, string fillKey, string textKey)
        {
            Color[] fills = ColorsOf(theme[fillKey]);
            Color text = (theme[textKey] as SolidColorBrush)?.Color ?? Colors.White;
            Color best = Colors.White;
            double most = 0;
            foreach (Color tint in new[] { Colors.White, Colors.Black })
                for (double part = 0.18; part <= 0.5; part += 0.01)
                {
                    double shown = double.MaxValue;
                    bool readable = true;
                    foreach (Color fill in fills)
                    {
                        Color lit = Mix(fill, tint, part);
                        shown = Math.Min(shown, Math.Abs(Lightness(lit) - Lightness(fill)));
                        readable &= Contrast(text, lit) >= Math.Min(4.5, Contrast(text, fill));
                    }
                    if (!readable) break;
                    if (shown > most) { most = shown; best = Color.FromArgb((byte)Math.Round(part * 255), tint.R, tint.G, tint.B); }
                    if (shown >= HoverSteps) return Frozen(best);
                }
            return Frozen(most > 0 ? best : Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF));
        }

        private static Brush Frozen(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        internal static double Contrast(Color a, Color b)
        {
            double la = Luminance(a), lb = Luminance(b);
            return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
        }

        internal static double Luminance(Color c)
        {
            static double Channel(byte v) { double x = v / 255.0; return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
            return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
        }

        /// <summary>CIE L*, how light a color looks: 0 is black and 100 is white.</summary>
        internal static double Lightness(Color c)
        {
            double y = Luminance(c);
            return y > 216.0 / 24389 ? 116 * Math.Pow(y, 1.0 / 3) - 16 : y * 24389 / 27;
        }

        /// <summary>The color brightened only as far as it takes to be <paramref name="lightness"/> light. It keeps its hue
        /// for as long as it can, and only then goes toward white.</summary>
        internal static Color Lighter(Color color, double lightness)
        {
            int strongest = Math.Max(color.R, Math.Max(color.G, color.B));
            for (double by = 1; strongest > 0 && strongest * by <= 255; by += 0.005)
            {
                Color c = Color.FromRgb((byte)Math.Round(color.R * by), (byte)Math.Round(color.G * by), (byte)Math.Round(color.B * by));
                if (Lightness(c) >= lightness) return c;
            }
            for (int step = 0; step < 255; step++)
            {
                Color c = Mix(color, Colors.White, step / 255.0);
                if (Lightness(c) >= lightness) return c;
            }
            return Colors.White;
        }

        private static Color Mix(Color a, Color b, double t) => Color.FromArgb(255,
            (byte)Math.Round(a.R + (b.R - a.R) * t), (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));
    }
}
