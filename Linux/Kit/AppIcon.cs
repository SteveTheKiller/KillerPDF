using System.Buffers.Binary;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace KillerPDF.Controls;

/// <summary>The window's icon, from the .ico frame drawn for its exact pixel size, or the master scaled down to it.</summary>
public sealed class AppIcon : Avalonia.Controls.Control
{
    internal static readonly object Main = new();
    private static readonly Dictionary<(Uri, int), Bitmap> Frames = [];
    public object? Source { get; set; }
    public AppIcon() => RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);

    /// <summary>As in Avalonia's Image, a picture is never mirrored.</summary>
    protected override bool BypassFlowDirectionPolicies => true;

    private static Bitmap Frame(Uri icon, int pixels)
    {
        if (Frames.TryGetValue((icon, pixels), out var made)) return made;
        using var file = Application.GetResourceStream(icon)!.Stream;
        var all = new MemoryStream(); file.CopyTo(all);
        var ico = all.ToArray();
        bool own = icon == DialogChrome.IconUri;
        for (int i = 0, n = BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(4)); i < n; i++)
        {
            var entry = ico.AsSpan(6 + i * 16, 16);
            var picture = new MemoryStream(ico, BinaryPrimitives.ReadInt32LittleEndian(entry[12..]), BinaryPrimitives.ReadInt32LittleEndian(entry[8..]));
            if ((entry[0] == 0 ? 256 : entry[0]) == pixels) return Frames[(icon, pixels)] = new Bitmap(picture);
            // Another icon has no master, so its last and largest frame is scaled down.
            if (!own && i == n - 1) return Frames[(icon, pixels)] = Bitmap.DecodeToWidth(picture, pixels, BitmapInterpolationMode.HighQuality);
        }
        using var master = AssetLoader.Open(new Uri("avares://KillerPDF/Resources/app-icon-master.png"));
        return Frames[(icon, pixels)] = Bitmap.DecodeToWidth(master, pixels, BitmapInterpolationMode.HighQuality);
    }
    public override void Render(Avalonia.Media.DrawingContext context)
    {
        if (Bounds.Width <= 0 || Source == null) return;
        // Pixels for one unit: the display's scale and the size a title bar has grown to. The picture lies on whole pixels.
        var top = TopLevel.GetTopLevel(this);
        double display = top?.RenderScaling ?? 1;
        Matrix at = top != null && Avalonia.VisualExtensions.TransformToVisual(this, top) is { } found ? found : Matrix.Identity;
        double unit = Math.Abs(at.M11) * display, x = at.M31 * display, y = at.M32 * display;
        // The app's own icon is set at startup, before any window.
        var frame = Frame(Source as Uri ?? DialogChrome.IconUri!, Math.Max(1, (int)Math.Round(Bounds.Width * unit)));
        context.DrawImage(frame, new Rect(0, 0, frame.PixelSize.Width, frame.PixelSize.Height),
            new Rect((Math.Round(x) - x) / unit * (at.M11 < 0 ? -1 : 1), (Math.Round(y) - y) / unit, frame.PixelSize.Width / unit, frame.PixelSize.Height / unit));
    }
}
