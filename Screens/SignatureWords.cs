using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using KillerPdf.Engine.Authoring;

namespace KillerPDF.Screens
{
    /// <summary>A visible signature's text in a script whose letters change with their neighbors, as a sharp picture
    /// the system wrote. The Windows app has the same in Controls/SignatureText.cs.</summary>
    internal static class SignatureWords
    {
        private const double Density = 4;

        internal static PdfImage? Shape(string text, double size, double width, double height)
        {
            // The first letter with a direction decides which side the lines start from.
            char first = text.FirstOrDefault(char.IsLetter);
            bool rightToLeft = first is >= '\u0590' and <= '\u08FF' or >= '\uFB1D' and <= '\uFEFC';
            var ink = new SolidColorBrush(Color.FromRgb(26, 26, 26));
            FormattedText written;
            // Every line is shown: a text that doesn't fit gets smaller.
            do
            {
                written = new FormattedText(text, CultureInfo.CurrentUICulture, rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
                    Typeface.Default, size, ink) { MaxTextWidth = width };
                size *= 0.95;
            } while (written.Height > height && size > 1);

            if (written.BuildGeometry(default) is not { } outline || outline.Bounds.Width <= 0) return null;
            double left = rightToLeft ? width - outline.Bounds.Right : 0;
            var pixels = new PixelSize((int)Math.Ceiling(width * Density), (int)Math.Ceiling(height * Density));
            using var picture = new RenderTargetBitmap(pixels, new Vector(96 * Density, 96 * Density));
            // As outlines: text drawn on nothing has hard edges, since the system smooths it for a screen's colors.
            using (var context = picture.CreateDrawingContext())
            using (context.PushTransform(Matrix.CreateTranslation(left, 0)))
                context.DrawGeometry(ink, null, outline);
            var bytes = new byte[pixels.Width * pixels.Height * 4];
            var pinned = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try { picture.CopyPixels(new PixelRect(pixels), pinned.AddrOfPinnedObject(), bytes.Length, pixels.Width * 4); }
            finally { pinned.Free(); }
            // The ink has one color, so only how much of it is there matters.
            for (int i = 0; i < bytes.Length; i += 4) (bytes[i], bytes[i + 1], bytes[i + 2]) = (26, 26, 26);
            return PdfImage.FromRgba(pixels.Width, pixels.Height, bytes);
        }
    }
}
