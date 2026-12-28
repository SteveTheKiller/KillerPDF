using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Rendering;
using Avalonia.VisualTree;
using KillerPDF.Controls;
using A = Avalonia;
using M = Avalonia.Media;
using W = System.Windows.Media;

namespace KillerPDF.Screens
{
    /// <summary>The film grain of the Windows app over a ground: the same tile, made by the same code
    /// (Controls/GrainTexture.cs), as strong as the theme says. It lies under everything that is read.</summary>
    internal sealed class Grain : Control
    {
        /// <summary>The setting's name in the Windows app. The app keeps it and tells <see cref="IsOn"/> before its first screen.</summary>
        internal const string Setting = "FilmGrain";

        private readonly M.ImageBrush? _tile;
        private readonly double _corner;

        internal Grain(Palette palette, double corner = 0)
        {
            (_corner, IsHitTestVisible) = (corner, false);
            if (palette.GrainOpacity <= 0) return;
            _tile = new() { Source = TileOf(palette), TileMode = M.TileMode.Tile, Stretch = M.Stretch.Fill, Opacity = palette.GrainOpacity };
            M.RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
        }

        internal static bool IsOn { get; set; } = true;

        /// <summary>Shows it or takes it away on everything there is, and on everything that comes.</summary>
        internal static void Turn(Control app, bool on)
        {
            IsOn = on;
            foreach (var grain in app.GetVisualDescendants().OfType<Grain>()) grain.InvalidateVisual();
        }

        private static Bitmap TileOf(Palette palette)
        {
            static W.Color Of(M.Color c) => W.Color.FromRgb(c.R, c.G, c.B);
            var lean = GrainTexture.LeanFor(Of(palette.Color("PrimaryBrush")), Of(palette.Color("BackgroundBrush")));
            int key = ((lean is { } c ? (c.R << 16) | (c.G << 8) | c.B : -1) + 1) * 2 + (palette.GrainHighlightsOnly ? 1 : 0);
            return GrainTexture.Cached(key, () => GrainTexture.Generate(lean, palette.GrainHighlightsOnly)).Picture;
        }

        public override void Render(M.DrawingContext to)
        {
            if (!IsOn || _tile?.Source is not Bitmap tile) return;
            // A phone is held closer than a monitor stands, so its specks are smaller. Each is a whole number
            // of the screen's own points, or they would be of different sizes.
            double scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
            double side = tile.PixelSize.Width * Math.Max(1, Math.Round(scaling * 0.75)) / scaling;
            _tile.DestinationRect = new(0, 0, side, side, A.RelativeUnit.Absolute);
            to.DrawRectangle(_tile, null, new A.Rect(Bounds.Size), _corner, _corner);
        }
    }

    /// <summary>A ground with the grain on it and, above that, its content.</summary>
    internal class Surface : Border
    {
        private Grain? _grain;

        /// <summary>Comes after the edge and the corners are set.</summary>
        internal void Cover(Palette palette)
        {
            if (_grain != null) VisualChildren.Remove(_grain);
            VisualChildren.Insert(0, _grain = new Grain(palette, Math.Max(0, CornerRadius.TopLeft - BorderThickness.Left)));
        }

        protected override A.Size MeasureOverride(A.Size available)
        {
            _grain?.Measure(available);
            return base.MeasureOverride(available);
        }

        protected override A.Size ArrangeOverride(A.Size size)
        {
            _grain?.Arrange(new A.Rect(size).Deflate(BorderThickness));
            return base.ArrangeOverride(size);
        }
    }
}
