using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KillerPDF.Controls
{
    /// <summary>
    /// The 98SE icons (Resources\icons\98). Pixel art goes soft or crooked when it is scaled, so every icon is drawn once for
    /// each size in <see cref="Drawn"/>. A larger size is one of those with every pixel doubled, tripled and so on, and a size
    /// in between has the next smaller one in its middle. <see cref="PixelImage"/> shows them.
    /// </summary>
    internal static class PixelArt
    {
        internal static readonly int[] Drawn = [16, 20, 24, 30, 32, 36, 40, 48];

        private static readonly Dictionary<(string Name, int Pixels), BitmapSource?> Made = [];
        private static readonly Dictionary<ImageSource, string> Names = [];

        /// <summary>The icon on a square of exactly this many pixels, or null when there is none by that name.</summary>
        internal static ImageSource? Picture(string name, int pixels)
        {
            pixels = Math.Max(pixels, Drawn[0]);
            lock (Made)
            {
                if (Made.TryGetValue((name, pixels), out var known)) return known;
                var (drawn, times) = Fit(pixels);
                var made = Load($"{name}_{drawn}") is { } art ? Compose(art, drawn, times, pixels) : null;
                if (made != null) Names[made] = name;
                return Made[(name, pixels)] = made;
            }
        }

        /// <summary>The icon a picture shows, or null for one that isn't from here.</summary>
        internal static string? NameOf(ImageSource? picture)
        {
            if (picture == null) return null;
            lock (Made) return Names.TryGetValue(picture, out string? name) ? name : null;
        }

        /// <summary>The drawing for a size, and how many times larger it is shown. From 32 up only the detailed drawings
        /// are enlarged, so a large icon never comes out of a 16. When two fit, the finer one is taken.</summary>
        internal static (int Drawn, int Times) Fit(int pixels)
        {
            var best = (Drawn: Drawn[0], Times: 1);
            foreach (int size in Drawn)
            {
                if (size > pixels || (pixels >= 32 && size < 30)) continue;
                int times = pixels / size;
                if (size * times >= best.Drawn * best.Times) best = (size, times);
            }
            return best;
        }

        private static BitmapSource? Load(string file)
        {
            System.IO.Stream? stream;
            try { stream = Application.GetResourceStream(new Uri($"/Resources/icons/98/{file}.png", UriKind.Relative))?.Stream; }
            catch (System.IO.IOException) { return null; }          // the app has no picture by that name
            if (stream == null) return null;
            using (stream) return BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        }

        private static BitmapSource Compose(BitmapSource art, int drawn, int times, int pixels)
        {
            var from = new byte[drawn * drawn * 4];
            new FormatConvertedBitmap(art, PixelFormats.Bgra32, null, 0).CopyPixels(from, drawn * 4, 0);
            var to = new byte[pixels * pixels * 4];
            int start = (pixels - drawn * times) / 2;
            for (int y = 0; y < drawn * times; y++)
                for (int x = 0; x < drawn * times; x++)
                    Buffer.BlockCopy(from, (y / times * drawn + x / times) * 4, to, ((start + y) * pixels + start + x) * 4, 4);
            var made = BitmapSource.Create(pixels, pixels, 96, 96, PixelFormats.Bgra32, null, to, pixels * 4);
            made.Freeze();          // frozen, so a list's background thread can ask for one
            return made;
        }
    }
}
