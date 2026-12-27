namespace KillerPDF.Controls;

/// <summary>
/// The theme's drop shadow drawn as the box shadow of a border. A blur effect is worked out again over the whole card for
/// every frame the pages scroll, which costs more than the pages do without a graphics card.
/// </summary>
public sealed class EdgeShadow : AvaloniaObject
{
    public static readonly AttachedProperty<IEffect?> FromProperty = AvaloniaProperty.RegisterAttached<EdgeShadow, Border, IEffect?>("From");
    public static IEffect? GetFrom(Border border) => border.GetValue(FromProperty);
    public static void SetFrom(Border border, IEffect? shadow) => border.SetValue(FromProperty, shadow);
    static EdgeShadow() => FromProperty.Changed.AddClassHandler<Border>((border, e) =>
    {
        if (e.NewValue is not Avalonia.Media.DropShadowEffectBase shadow) { border.BoxShadow = default; return; }
        // Both kinds count down the screen: a Direction of 270 gives an OffsetY above zero.
        var (x, y) = shadow switch
        {
            Avalonia.Media.DropShadowDirectionEffect d => (d.OffsetX, d.OffsetY),
            Avalonia.Media.DropShadowEffect d => (d.OffsetX, d.OffsetY),
            _ => (0d, 0d),
        };
        border.BoxShadow = new(new Avalonia.Media.BoxShadow { OffsetX = x, OffsetY = y, Blur = shadow.BlurRadius,
            Color = new Avalonia.Media.Color((byte)Math.Round(shadow.Color.A * shadow.Opacity), shadow.Color.R, shadow.Color.G, shadow.Color.B) });
    });
}
