using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace KillerPDF.Screens
{
    /// <summary>What KillerPDF has of its own in the kit's Kit/Kit.cs: its sign, its icon, and what its words, colors and icons are called.</summary>
    internal sealed partial class Kit
    {
        internal const string ChosenWord = "Phone_Chosen", ShowWord = "Phone_ShowPassword", HideWord = "Phone_HidePassword", FieldBrush = "InputFieldBrush", CloseIcon = "x", ThemeWord = "Theme", AccentWord = "Color_";
        internal static string NameOf(string theme) => "Theme_" + theme;

        // Icons with a thicker line, and those that turn around where text runs from right to left.
        private static readonly HashSet<string> Dots = ["more"];
        private static readonly HashSet<string> Directions = ["left", "right", "back"];

        /// <summary>The app's name as its sign, in the two typefaces and the proportion of the Windows app:
        /// "PDF" half again as large as "Killer" (TitleWordmarkBoldSize over TitleWordmarkSize). It is one
        /// name, so a screen reader hears it once.</summary>
        internal TextBlock Wordmark(double size)
        {
            // One line of two runs, so both words stand on the same baseline. Two blocks centered on each other
            // drop the bigger word below the smaller one.
            var mark = new TextBlock
            {
                FlowDirection = FlowDirection.LeftToRight,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.NoWrap,
                ClipToBounds = false,   // the drip of the D hangs below the line
            };
            mark.Inlines = new Avalonia.Controls.Documents.InlineCollection
            {
                new Avalonia.Controls.Documents.Run("Killer") { FontFamily = Punktype, FontSize = size, Foreground = P.Flat("TextBrush") },
                new Avalonia.Controls.Documents.Run("PDF") { FontFamily = Lacquer, FontSize = size * 1.5, Foreground = P.Flat("AccentLogo") },
            };
            AutomationProperties.SetName(mark, "KillerPDF");
            return mark;
        }

        /// <summary>The icon with the name beside it. The word "Killer", from the top of its K to its baseline, is
        /// level with the middle of the icon, so the icon hangs below the baseline. The taller "PDF" and the
        /// drip of its D hang free, or the name would look low.</summary>
        internal Control Brand(double icon, double size, double gap)
        {
            var line = new FormattedText("K", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Punktype), size, Brushes.Black);   // without a brush there is no outline
            var mark = Wordmark(size);
            mark.Measure(Size.Infinity);
            var shown = mark.TextLayout.TextLines[0];
            double low = (line.BuildGeometry(default)!.Bounds.Top - line.Baseline) / 2 + shown.Baseline - shown.Height / 2;
            low += icon * 3 / 256;   // kp-icon.png is drawn 3 of its 256 pixels above its own middle
            mark.Margin = new(0, -low, 0, low);
            return new StackPanel { Orientation = Orientation.Horizontal, Spacing = gap, Children = { AppIcon(icon), mark } };
        }

        private static Bitmap? _icon;

        internal static Image AppIcon(double size)
        {
            _icon ??= new Bitmap(AssetLoader.Open(new Uri("avares://KillerPDF.Screens/Assets/kp-icon.png")));
            var image = new Image { Source = _icon, Width = size, Height = size };
            RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.HighQuality);
            return image;
        }
    }
}
