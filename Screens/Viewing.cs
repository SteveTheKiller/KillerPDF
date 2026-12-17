using Avalonia;
using Avalonia.Controls;
using KillerPdf.Engine.Documents;

namespace KillerPDF.Screens
{
    /// <summary>Inverted document colors, as on Windows: white pages turn black and black words white, for
    /// reading in the dark. Pictures keep their own colors unless they are turned too. The file itself is
    /// never changed.</summary>
    internal static class Viewing
    {
        internal const string InvertSetting = "DocInvert", ImagesSetting = "DocInvertImages";

        internal static bool Inverted => Options.Is(InvertSetting);

        internal static bool ImagesToo => Options.Is(ImagesSetting);

        /// <summary>A drawn page as it is shown.</summary>
        internal static Picture Shown(PdfFile file, int index, Picture picture) =>
            Inverted ? Invert(picture, ImagesToo ? [] : Pictures(file, index)) : picture;

        /// <summary>Where the pictures on a page are, as parts of the page as it is shown.</summary>
        internal static IReadOnlyList<Rect> Pictures(PdfFile file, int index)
        {
            try
            {
                var page = file.Info[index];
                return [.. new PdfPageContentReader(file.Document).Read(index).GetImages()
                    .Select(image => Marks.ContentToShown(page, image.BoundingBox).Intersect(new Rect(0, 0, 1, 1)))
                    .Where(r => r.Width > 0 && r.Height > 0)];
            }
            // A page whose content cannot be read is turned whole.
            catch (Exception ex) when (ex is not OutOfMemoryException) { return []; }
        }

        /// <summary>Every pixel turned to its opposite, but those in the parts kept.</summary>
        internal static Picture Invert(Picture picture, IReadOnlyList<Rect> keep)
        {
            var pixels = (byte[])picture.Pixels.Clone();
            int width = picture.Width, height = picture.Height;
            // To the nearest pixel: a picture's blended edge row turned with the page leaves no light seam.
            var kept = keep.Select(r => (
                X0: Math.Max(0, (int)Math.Round(r.X * width)), X1: Math.Min(width, (int)Math.Round(r.Right * width)),
                Y0: Math.Max(0, (int)Math.Round(r.Y * height)), Y1: Math.Min(height, (int)Math.Round(r.Bottom * height)))).ToArray();
            for (int y = 0; y < height; y++)
            {
                int row = y * width * 4;
                for (int x = 0; x < width; x++)
                {
                    bool left = false;
                    foreach (var k in kept)
                        if (x >= k.X0 && x < k.X1 && y >= k.Y0 && y < k.Y1) { left = true; break; }
                    if (left) continue;
                    int at = row + x * 4;
                    pixels[at] = (byte)(255 - pixels[at]);
                    pixels[at + 1] = (byte)(255 - pixels[at + 1]);
                    pixels[at + 2] = (byte)(255 - pixels[at + 2]);
                }
            }
            return picture with { Pixels = pixels };
        }

        /// <summary>The two switches, in a card.</summary>
        internal static void Choose(AppView app)
        {
            var (k, w) = (app.Kit, app.Kit.W);
            Control images = null!;
            void Again()
            {
                images.IsEnabled = Inverted;
                app.Viewer?.Repaint();
            }
            var invert = k.Switch(Inverted, w["DocInvertSetting"], on => { Options.Set(InvertSetting, on); Again(); });
            images = k.Switch(ImagesToo, w["InvertImagesToo"], on => { Options.Set(ImagesSetting, on); Again(); });
            images.IsEnabled = Inverted;
            var body = new StackPanel { Spacing = 14, Children = { Line(k, w["DocInvertSetting"], invert), Line(k, w["InvertImagesToo"], images) } };
            Dialogs.Custom(app, w["DocInvertSetting"], body);
        }

        private static Grid Line(Kit k, string name, Control control)
        {
            Grid.SetColumn(control, 1);
            return new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 14, Margin = new(8, 0, 4, 0), Children = { k.Text(name), control } };
        }
    }
}
