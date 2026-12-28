using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using KillerPDF.Controls;

namespace KillerPDF.Screens
{
    /// <summary>
    /// The ink of Trash Polka behind the app, the same pictures as in the Windows app
    /// (Controls/TrashPolkaInk.cs). They are drawn once for the size of the screen, on another thread.
    /// Until they are there, and after every change of size, the brushes show the plain color.
    /// </summary>
    internal sealed class Ink
    {
        /// <summary>The ground of a button that lets the picture show through.</summary>
        internal const string Button = "Button";

        /// <summary>How much smaller than in a window on a monitor the pictures are drawn.</summary>
        internal const double Scale = 0.8;

        // The theme's color below, which picture, and how strong it is.
        private static readonly (string Name, string Ground, int Seed, double Strength)[] Parts =
        [
            ("PaneBrush", "PaneBrush", TrashPolkaInk.WindowSeed, 0.13),
            ("BackgroundBrush", "BackgroundBrush", TrashPolkaInk.BackgroundSeed, TrashPolkaInk.BackgroundOpacity),
            ("MenuBackgroundBrush", "MenuBackgroundBrush", TrashPolkaInk.BackgroundSeed, TrashPolkaInk.PopupOpacity),
            (Button, "BackgroundBrush", TrashPolkaInk.WindowSeed, TrashPolkaInk.PaneOpacity),
        ];

        // The random numbers and the shared brushes of the drawing are for one thread at a time.
        private static readonly SemaphoreSlim OneAtATime = new(1);

        private readonly Palette _palette;
        private readonly Action<Exception> _log;
        private readonly Dictionary<string, ImageBrush> _brushes;
        private (PixelSize Size, double Scaling) _drawnFor;
        private CancellationTokenSource? _drawing;

        internal Ink(Palette palette, Action<Exception> log)
        {
            (_palette, _log) = (palette, log);
            _brushes = Parts.ToDictionary(p => p.Name, p => Plain(new ImageBrush(), p.Ground));
        }

        internal static bool Has(Palette palette) => palette.Theme == "TrashPolka";
        internal bool IsFor(Palette palette) => (palette.Theme, palette.Accent) == (_palette.Theme, _palette.Accent);

        internal IBrush? this[string name] => _brushes.GetValueOrDefault(name);

        private ImageBrush Plain(ImageBrush brush, string ground)
        {
            var dot = new RenderTargetBitmap(new PixelSize(1, 1));
            using (var to = dot.CreateDrawingContext()) to.FillRectangle(_palette.Flat(ground), new(0, 0, 1, 1));
            brush.Stretch = Stretch.Fill;
            Swap(brush, dot);
            return brush;
        }

        // What was on the screen until now may still be in a frame that is being drawn.
        private static void Swap(ImageBrush brush, Bitmap picture)
        {
            var before = brush.Source as Bitmap;
            brush.Source = picture;
            if (before != null) DispatcherTimer.RunOnce(before.Dispose, TimeSpan.FromSeconds(2));
        }

        /// <summary>Draws the pictures for a screen of this size, unless they are for it already.</summary>
        internal async void Draw(Size size, double scaling)
        {
            var pixels = PixelSize.FromSize(size, scaling);
            // With the screen off, Android leaves a surface one pixel wide.
            if (pixels.Width < 100 || pixels.Height < 100 || _drawnFor == (pixels, scaling)) return;
            if (_drawnFor != default) foreach (var part in Parts) Plain(_brushes[part.Name], part.Ground);
            _drawnFor = (pixels, scaling);
            Stop();
            var stop = (_drawing = new()).Token;
            try
            {
                var pictures = await Task.Run(() => Pictures(size, pixels, scaling, stop), stop);
                if (stop.IsCancellationRequested) { foreach (var picture in pictures) picture.Dispose(); return; }
                for (int i = 0; i < Parts.Length; i++)
                {
                    var brush = _brushes[Parts[i].Name];
                    (brush.Stretch, brush.AlignmentX, brush.AlignmentY) = (Stretch.None, AlignmentX.Left, AlignmentY.Top);
                    Swap(brush, pictures[i]);
                }
            }
            catch (OperationCanceledException) { }
            // Without the pictures the theme has its plain colors, and everything works.
            catch (Exception ex) { _log(ex); }
        }

        /// <summary>Another theme took over.</summary>
        internal void Stop() => _drawing?.Cancel();

        private Bitmap[] Pictures(Size size, PixelSize pixels, double scaling, CancellationToken stop)
        {
            OneAtATime.Wait(stop);
            var pieces = new Dictionary<int, RenderTargetBitmap>();
            try
            {
                var color = _palette.Color("PrimaryBrush");
                var accent = System.Windows.Media.Color.FromRgb(color.R, color.G, color.B);
                var dpi = new Vector(96 * scaling, 96 * scaling);
                foreach (int seed in Parts.Select(p => p.Seed).Distinct())
                {
                    stop.ThrowIfCancellationRequested();
                    var drawing = TrashPolkaInk.DrawFrozen(accent, new(Math.Ceiling(size.Width / Scale), Math.Ceiling(size.Height / Scale)), seed);
                    var piece = pieces[seed] = new RenderTargetBitmap(pixels, dpi);
                    using var to = piece.CreateDrawingContext();
                    using (to.PushTransform(Matrix.CreateScale(Scale, Scale))) drawing.Draw(to);
                }
                stop.ThrowIfCancellationRequested();
                var area = new Rect(size);
                return [.. Parts.Select(part =>
                {
                    var picture = new RenderTargetBitmap(pixels, dpi);
                    using var to = picture.CreateDrawingContext();
                    to.FillRectangle(_palette.Flat(part.Ground), area.Inflate(1));
                    using (to.PushOpacity(part.Strength)) to.DrawImage(pieces[part.Seed], area);
                    return (Bitmap)picture;
                })];
            }
            finally
            {
                foreach (var piece in pieces.Values) piece.Dispose();
                OneAtATime.Release();
            }
        }
    }
}
