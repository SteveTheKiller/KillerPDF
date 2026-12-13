// The Windows theme crossfade on this toolkit's own overlay layer. Both sides are pictures here too, so no live text takes part.
using Avalonia.Animation;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Picture = Avalonia.Media.Imaging.RenderTargetBitmap;

namespace KillerPDF.Controls;

internal static class ThemeTransition
{
    private const int DurationMs = 180;
    private static readonly Dictionary<Avalonia.Controls.Control, Avalonia.Controls.Panel> Active = [];

    internal static void CrossFade(Avalonia.Controls.Control surface, Action applyTheme)
    {
        // A second theme picked during a fade replaces the pair that is still up.
        if (Active.TryGetValue(surface, out var running)) Drop(surface, running);
        var layer = AdornerLayer.GetAdornerLayer(surface);
        var before = layer == null ? null : Snapshot(surface);
        applyTheme();
        if (layer == null || before == null) return;
        surface.UpdateLayout();
        if (Snapshot(surface) is not { } after) { before.Dispose(); return; }

        var old = new Avalonia.Controls.Image
        {
            Source = before, Stretch = Avalonia.Media.Stretch.Fill,
            Transitions = [new DoubleTransition { Property = Avalonia.Visual.OpacityProperty, Duration = TimeSpan.FromMilliseconds(DurationMs), Easing = new Avalonia.Animation.Easings.QuadraticEaseOut() }],
        };
        var pair = new Avalonia.Controls.Panel
        {
            IsHitTestVisible = false,
            Children = { new Avalonia.Controls.Image { Source = after, Stretch = Avalonia.Media.Stretch.Fill }, old },
        };
        AdornerLayer.SetAdornedElement(pair, surface);
        layer.Children.Add(pair);
        Active[surface] = pair;
        Dispatcher.UIThread.Post(() => old.Opacity = 0, DispatcherPriority.Loaded);
        DispatcherTimer.RunOnce(() => Drop(surface, pair), TimeSpan.FromMilliseconds(DurationMs + 120));
    }

    /// <summary>Takes a pair down and frees its pictures. Asking again for the same pair does nothing.</summary>
    private static void Drop(Avalonia.Controls.Control surface, Avalonia.Controls.Panel pair)
    {
        if (!Active.TryGetValue(surface, out var current) || !ReferenceEquals(current, pair)) return;
        Active.Remove(surface);
        (pair.Parent as Avalonia.Controls.Panel)?.Children.Remove(pair);
        foreach (var image in pair.Children.OfType<Avalonia.Controls.Image>()) { (image.Source as IDisposable)?.Dispose(); image.Source = null; }
    }

    private static Picture? Snapshot(Avalonia.Controls.Control surface)
    {
        if (surface.Bounds.Width < 1 || surface.Bounds.Height < 1) return null;
        double scale = Avalonia.Controls.TopLevel.GetTopLevel(surface)?.RenderScaling ?? 1;
        var size = new Avalonia.PixelSize((int)Math.Ceiling(surface.Bounds.Width * scale), (int)Math.Ceiling(surface.Bounds.Height * scale));
        var picture = new Picture(size, new Avalonia.Vector(96 * scale, 96 * scale));
        picture.Render(surface);
        return picture;
    }
}
