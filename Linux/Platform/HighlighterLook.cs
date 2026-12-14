// Controls/Viewer/HighlighterLook.cs for Linux. The drawing library here blends, so a mark multiplies whatever was painted before it
// on the page, and needs no copy of the page to look through.
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;

namespace KillerPDF.Controls;

/// <summary>The on-screen look of a highlighter mark: the paper takes the color and the text stays dark at any opacity, as in the saved
/// copy. In dark mode, where the page shows inverted, the mark shows that look inverted too, except over the pictures dark mode keeps.</summary>
internal static class HighlighterLook
{
    /// <summary>How the page under a mark is shown: inverted by dark mode or not, and the page-relative regions dark mode keeps as they are.</summary>
    internal sealed record Dark(bool Inverted, IReadOnlyList<Rect> Kept) { internal static readonly Dark Off = new(false, []); }

    internal static Avalonia.Controls.Control Build(Canvas canvas, Rect bounds, Geometry? carved, Color color, Dark dark)
        => new Mark(bounds, carved, color) { Look = dark, Width = canvas.Width, Height = canvas.Height, IsHitTestVisible = false };

    internal static void Refresh(Canvas canvas, Dark dark) => Refresh(canvas, () => dark);
    /// <summary>Gives the marks on a page dark mode's new look. <paramref name="dark"/> is asked once, and only when there is a mark.</summary>
    internal static void Refresh(Canvas canvas, Func<Dark>? dark = null)
    {
        if (dark is null) return;   // what lies under a mark is drawn again by itself
        Dark? asked = null;
        foreach (var mark in canvas.Children.OfType<Mark>()) { mark.Look = asked ??= dark(); mark.InvalidateVisual(); }
    }

    internal static Rect KeptOnPage(double left, double top, double right, double bottom, int rotation) =>
        (((rotation % 360) + 360) % 360) switch
        {
            90 => new Rect(1 - bottom, left, bottom - top, right - left),
            180 => new Rect(1 - right, 1 - bottom, right - left, bottom - top),
            270 => new Rect(top, 1 - right, bottom - top, right - left),
            _ => new Rect(left, top, right - left, bottom - top),
        };

    /// <summary>As large as the page, so a kept picture's share of the page is its place in here.</summary>
    private sealed class Mark(Rect bounds, Geometry? carved, Color color) : Avalonia.Controls.Control
    {
        internal Dark Look = Dark.Off;
        public override void Render(Avalonia.Media.DrawingContext context)
        {
            var page = new Rect(Bounds.Size);
            IReadOnlyList<Rect> kept = Look.Inverted ? [.. Look.Kept.Select(r => new Rect(r.X * page.Width, r.Y * page.Height, r.Width * page.Width, r.Height * page.Height))] : [];
            using (carved is null ? default : context.PushGeometryClip(carved))
                context.Custom(new Blend(carved is null ? bounds : carved.Bounds, color, Look.Inverted, kept));
        }
    }

    private sealed class Blend(Rect bounds, Color color, bool inverted, IReadOnlyList<Rect> kept) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public bool HitTest(Point p) => false;
        public bool Equals(ICustomDrawOperation? other) => ReferenceEquals(this, other);
        public void Dispose() { }
        public void Render(ImmediateDrawingContext context)
        {
            if (context.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } skia) return;
            using var lease = skia.Lease();
            SKCanvas on = lease.SkCanvas;
            SKRect place = Box(bounds);
            using var multiply = new SKPaint { Color = new(color.R, color.G, color.B, color.A), BlendMode = SKBlendMode.Multiply, IsAntialias = true };
            if (!inverted) { on.DrawRect(place, multiply); return; }
            // Over an inverted page, screening with the inverted color is the multiplied look inverted.
            using var screen = new SKPaint { Color = new((byte)(255 - color.R), (byte)(255 - color.G), (byte)(255 - color.B), color.A), BlendMode = SKBlendMode.Screen, IsAntialias = true };
            on.Save();
            foreach (var picture in kept) on.ClipRect(Box(picture), SKClipOperation.Difference);
            on.DrawRect(place, screen);
            on.Restore();
            if (kept.Count == 0) return;
            using var pictures = new SKPath();
            foreach (var picture in kept) pictures.AddRect(Box(picture));
            on.Save();
            on.ClipPath(pictures);
            on.DrawRect(place, multiply);
            on.Restore();
        }
        private static SKRect Box(Rect r) => new((float)r.Left, (float)r.Top, (float)r.Right, (float)r.Bottom);
    }
}
