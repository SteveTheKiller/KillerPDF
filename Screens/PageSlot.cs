using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.VisualTree;

namespace KillerPDF.Screens
{
    /// <summary>The place of one page: white paper at the page's own shape, and its picture once it is drawn.
    /// The picture is let go of again when the page is far out of sight.</summary>
    internal sealed class PageSlot : Border
    {
        private readonly Image _image = new() { Stretch = Stretch.Fill };
        private WriteableBitmap? _bitmap;

        internal PageSlot(int index)
        {
            Index = index;
            Background = Brushes.White;
            Child = _image;
            // A page reads the way it was printed in every language, and a place on it is counted from its left.
            FlowDirection = FlowDirection.LeftToRight;
        }

        internal int Index { get; }

        /// <summary>How many pixels wide the picture is. Zero while there is none.</summary>
        internal int DrawnWidth { get; private set; }

        internal bool IsDrawn => _bitmap != null;

        internal void Show(Picture picture)
        {
            var bitmap = new WriteableBitmap(new PixelSize(picture.Width, picture.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
            using (var buffer = bitmap.Lock())
            {
                int row = picture.Width * 4;
                for (int y = 0; y < picture.Height; y++)
                    Marshal.Copy(picture.Pixels, y * row, buffer.Address + y * buffer.RowBytes, row);
            }
            Drop();
            (_bitmap, DrawnWidth, _image.Source) = (bitmap, picture.Width, bitmap);
        }

        /// <summary>The page changed. What is shown stays until the new picture takes its place.</summary>
        internal void Stale() => DrawnWidth = 0;

        internal void Drop()
        {
            _image.Source = null;
            _bitmap?.Dispose();
            (_bitmap, DrawnWidth) = (null, 0);
        }

        /// <summary>The color of a pixel of the picture, for tests. Null while nothing is drawn.</summary>
        internal Color? PixelAt(double x, double y)
        {
            if (_bitmap is not { } bitmap) return null;
            using var buffer = bitmap.Lock();
            int px = Math.Clamp((int)(x * bitmap.PixelSize.Width), 0, bitmap.PixelSize.Width - 1);
            int py = Math.Clamp((int)(y * bitmap.PixelSize.Height), 0, bitmap.PixelSize.Height - 1);
            var bgra = new byte[4];
            Marshal.Copy(buffer.Address + py * buffer.RowBytes + px * 4, bgra, 0, 4);
            return Color.FromArgb(bgra[3], bgra[2], bgra[1], bgra[0]);
        }

        /// <summary>True when any part of the slot is within this far of what the scroller shows.</summary>
        internal bool IsNear(ScrollViewer scroller, double margin)
        {
            if (!this.IsAttachedToVisualTree() || this.TranslatePoint(default, scroller) is not { } at) return false;
            var shown = new Rect(scroller.Bounds.Size).Inflate(margin);
            return shown.Intersects(new Rect(at, Bounds.Size));
        }
    }

    /// <summary>Draws pages one after the other away from the screen's thread. A new request calls off the
    /// one before, so scrolling fast draws only where it stops.</summary>
    internal sealed class Drawing(Func<PdfFile> file, Action<Exception> failed)
    {
        private CancellationTokenSource _pass = new();

        /// <summary>Done when everything asked for so far is drawn.</summary>
        internal Task Done { get; private set; } = Task.CompletedTask;

        internal void Draw(IReadOnlyList<(PageSlot Slot, int Width)> wanted)
        {
            _pass.Cancel();
            _pass = new CancellationTokenSource();
            Done = Run(wanted, _pass.Token, Done);
        }

        internal void Stop() => _pass.Cancel();

        private async Task Run(IReadOnlyList<(PageSlot Slot, int Width)> wanted, CancellationToken cancel, Task before)
        {
            await before;
            foreach (var (slot, width) in wanted)
            {
                if (cancel.IsCancellationRequested) return;
                try
                {
                    var now = file();
                    var picture = await Task.Run(() => now.Render(slot.Index, width, cancel), cancel);
                    if (!cancel.IsCancellationRequested) slot.Show(picture);
                }
                catch (OperationCanceledException) { return; }
                catch (Exception ex) when (ex is not OutOfMemoryException) { failed(ex); }
            }
        }
    }
}
