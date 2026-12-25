using Avalonia.Media.Imaging;

namespace KillerPDF.Controls;

/// <summary>
/// The Linux twin of Icons/PixelImage.cs: a picture that shows a Killer icon in the drawing made for the pixels it covers,
/// starting on a whole one. Avalonia's Image can't be drawn differently, so this is a control of its own.
/// </summary>
public sealed class PixelImage : Avalonia.Controls.Control
{
    public static readonly StyledProperty<IImage?> SourceProperty = Avalonia.Controls.Image.SourceProperty.AddOwner<PixelImage>();
    public static readonly StyledProperty<Stretch> StretchProperty = Avalonia.Controls.Image.StretchProperty.AddOwner<PixelImage>();

    private string? _name;
    private (Rect Area, int Pixels) _drawn;

    static PixelImage()
    {
        AffectsRender<PixelImage>(SourceProperty, StretchProperty);
        AffectsMeasure<PixelImage>(SourceProperty, StretchProperty);
    }

    /// <summary>Scrolling and a changed text size move an icon without asking it to draw itself again.</summary>
    public PixelImage() => LayoutUpdated += (_, _) => { if (_name != null && Spot() != _drawn) InvalidateVisual(); };

    public IImage? Source { get => GetValue(SourceProperty); set => SetValue(SourceProperty, value); }
    public Stretch Stretch { get => GetValue(StretchProperty); set => SetValue(StretchProperty, value); }

    /// <summary>As in Avalonia's Image, a picture is never mirrored.</summary>
    protected override bool BypassFlowDirectionPolicies => true;

    protected override Size MeasureOverride(Size availableSize) => Source is { } picture ? Stretch.CalculateSize(availableSize, picture.Size) : default;
    protected override Size ArrangeOverride(Size finalSize) => Source is { } picture ? Stretch.CalculateSize(finalSize, picture.Size) : default;

    public override void Render(Avalonia.Media.DrawingContext context)
    {
        if (Source is not { } picture || Bounds.Width <= 0 || Bounds.Height <= 0) return;
        _name = PixelArt.NameOf(picture);
        _drawn = _name != null ? Spot() : default;
        // Shrinking a large picture in Avalonia's usual way skips most of its pixels, which leaves a jagged one.
        if (_drawn.Pixels > 0 && PixelArt.Picture(_name!, _drawn.Pixels) is { } icon)
        {
            using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = icon.Size.Width == _drawn.Pixels ? BitmapInterpolationMode.None : BitmapInterpolationMode.HighQuality }))
                context.DrawImage(icon, new Rect(icon.Size), _drawn.Area);
            return;
        }
        bool large = picture.Size.Width > Bounds.Width * (TopLevel.GetTopLevel(this)?.RenderScaling ?? 1) * 1.5;
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = large ? BitmapInterpolationMode.HighQuality : BitmapInterpolationMode.Unspecified }))
            context.DrawImage(picture, new Rect(picture.Size), new Rect(Bounds.Size));
    }

    /// <summary>The whole pixels of the screen nearest to this picture's place, in its own units, and how many there are across.</summary>
    private (Rect Area, int Pixels) Spot()
    {
        if (TopLevel.GetTopLevel(this) is not { } top || Avalonia.VisualExtensions.TransformToVisual(this, top) is not { } way) return default;
        double scale = top.RenderScaling;
        var place = new Rect(Bounds.Size).TransformToAABB(way);
        double wide = place.Width * scale, high = place.Height * scale;
        int pixels = (int)Math.Round(Math.Min(wide, high));
        if (pixels < 1) return default;
        double unit = Bounds.Width / wide, x = place.X * scale, y = place.Y * scale;
        return (new Rect((Math.Round(x + (wide - pixels) / 2) - x) * unit, (Math.Round(y + (high - pixels) / 2) - y) * unit, pixels * unit, pixels * unit), pixels);
    }
}
