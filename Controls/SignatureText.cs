using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerPdf.Engine.Authoring;

namespace KillerPDF.Controls
{
    /// <summary>Text in a script whose letters change with their neighbors, as a sharp picture the system wrote.</summary>
    internal static class SignatureText
    {
        // Four pixels to a point is as sharp as a good printer.
        private const double Density = 4;

        internal static PdfImage? Shape(string text, double size, double width, double height)
        {
            // The first letter with a direction decides which side the lines start from.
            char first = text.FirstOrDefault(char.IsLetter);
            bool rightToLeft = first is >= '\u0590' and <= '\u08FF' or >= '\uFB1D' and <= '\uFEFC';
            var face = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            var ink = new SolidColorBrush(Color.FromRgb(26, 26, 26));
            FormattedText written;
            // Every line is shown: a text that doesn't fit gets smaller.
            do
            {
                written = new FormattedText(text, CultureInfo.CurrentUICulture,
                    rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, face, size, ink, 1.0) { MaxTextWidth = width };
                size *= 0.95;
            } while (written.Height > height && size > 1);

            if (written.BuildGeometry(new Point(0, 0)) is not { } outline || outline.Bounds.Width <= 0) return null;
            double left = rightToLeft ? width - outline.Bounds.Right : 0;
            int across = (int)Math.Ceiling(width * Density), down = (int)Math.Ceiling(height * Density);
            var drawing = new DrawingVisual();
            // As outlines: Linux gives text drawn on nothing hard edges, since it smooths it for a screen's colors.
            using (DrawingContext context = drawing.RenderOpen()) context.DrawGeometry(ink, null, written.BuildGeometry(new Point(left, 0)));
            var picture = new RenderTargetBitmap(across, down, 96 * Density, 96 * Density, PixelFormats.Pbgra32);
            picture.Render(drawing);
            byte[] pixels = new byte[across * down * 4];
            picture.CopyPixels(pixels, across * 4, 0);
            // The ink has one color, so only how much of it is there matters.
            for (int i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 1], pixels[i + 2]) = (26, 26, 26);
            return PdfImage.FromRgba(across, down, pixels);
        }
    }
}
