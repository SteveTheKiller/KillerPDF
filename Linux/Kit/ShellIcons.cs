// File and folder pictures. Windows asks Explorer for them; here they come from the desktop's icon theme (IconTheme.cs),
// and the drawn ones below stand in where a desktop has no theme or no picture reader.
namespace KillerPDF.Services;

internal static class ShellIcons
{
    private static readonly HashSet<string> Pictures = new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".jpe", ".jfif", ".bmp", ".gif", ".webp", ".tif", ".tiff" };
    private static readonly Dictionary<(string, int, long, long), IImage?> Thumbs = [];
    private static readonly Lazy<IImage> Folder = new(() => Draw(
        ("M1,3 H6 L7.5,4.5 H15 V13 H1 Z", "#D9A521"), ("M1,6 H15 V13.5 H1 Z", "#FFD84A")));
    private static readonly Lazy<IImage> Page = new(() => Draw(
        ("M3,1 H10 L13,4 V15 H3 Z", "#8A9099"), ("M3.7,1.7 H9.6 V4.4 H12.3 V14.3 H3.7 Z", "#F4F6F8"), ("M5,7 H11 V7.8 H5 Z M5,9.2 H11 V10 H5 Z M5,11.4 H9 V12.2 H5 Z", "#8A9099")));
    private static readonly Lazy<IImage> Picture = new(() => Draw(
        ("M1,2.5 H15 V13.5 H1 Z", "#8A9099"), ("M1.8,3.3 H14.2 V12.7 H1.8 Z", "#BFE3FF"), ("M1.8,12.7 V10.5 L5.5,6.8 L9,10.2 L11,8.4 L14.2,11.4 V12.7 Z", "#3C9A5F"), ("M10.5,4.6 H12.5 V6.6 H10.5 Z", "#FFD84A")));
    private static readonly Lazy<IImage> Drive = new(() => Draw(
        ("M1,5 H15 V12 H1 Z", "#6C737C"), ("M1.8,5.8 H14.2 V11.2 H1.8 Z", "#C9CED4"), ("M11.2,8 H13 V9.8 H11.2 Z", "#2FB457"), ("M3,8.4 H9 V9.4 H3 Z", "#6C737C")));

    private static readonly Lazy<MimeIcons?> Types = new(MimeIcons.FromSystem);
    private static readonly Lazy<Dictionary<string, string>> Known = new(SpecialFolders);

    /// <summary>The folders with an icon of their own, and its name in the desktop's icon theme.</summary>
    internal static IReadOnlyDictionary<string, string> Specials => Known.Value;

    // The Killer icons come first (Icons/KillerIcons.cs), then the desktop's.
    internal static IImage? Sized(string path, bool isFolder, int size) => KillerIcons.For(path, isFolder, size) ?? Of(path, isFolder, size);
    internal static IImage? Small(string path, bool isFolder) => Sized(path, isFolder, 16);
    internal static IImage? Large(string path, bool isFolder) => Sized(path, isFolder, 32);

    /// <summary>
    /// Reads a listing's icons ahead, at both the list's size and the large view's, on the worker that listed it. Each is
    /// cached by its type, so this costs a folder one theme read and two decodes per type, and the rows on the interface's
    /// thread then only look them up. It is only a head start: an icon that cannot be read here is read again by its row,
    /// and never costs the listing itself.
    /// </summary>
    internal static void Warm(IEnumerable<(string Path, bool IsFolder)> rows, CancellationToken token)
    {
        try
        {
            foreach (var (path, isFolder) in rows)
            {
                if (token.IsCancellationRequested) return;
                Small(path, isFolder);
                Large(path, isFolder);
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException) { System.Diagnostics.Trace.WriteLine(e.Message); }
    }

    internal static IImage? Place(string path)
    {
        bool removable = path.StartsWith("/media/") || path.StartsWith("/run/media/");
        if (path != "/" && !removable && !path.StartsWith("/mnt")) return Small(path, true);
        return KillerIcons.Named(removable ? IconNames.UsbDrive : IconNames.Drive, 16)
            ?? IconTheme.Icon(removable ? ["drive-removable-media", "drive-harddisk"] : ["drive-harddisk"], 16) ?? Drive.Value;
    }

    private static IImage? Of(string path, bool isFolder, int size)
    {
        if (isFolder)
            return IconTheme.Icon(Specials.TryGetValue(path.TrimEnd('/'), out string? special) ? [special, "folder"] : ["folder"], size) ?? Folder.Value;
        var names = Types.Value?.Names(Path.GetFileName(path)) ?? ["text-x-generic"];
        return IconTheme.Icon([.. names, "text-x-generic"], size) ?? (CanThumbnail(path) ? Picture.Value : Page.Value);
    }

    // The folders the desktop gives their own icons, as Explorer does: home, the desktop and the XDG user folders.
    private static Dictionary<string, string> SpecialFolders()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var found = new Dictionary<string, string>(StringComparer.Ordinal) { [home] = "user-home" };
        (string Key, string Icon)[] kinds =
        [
            ("XDG_DESKTOP_DIR", "user-desktop"), ("XDG_DOCUMENTS_DIR", "folder-documents"), ("XDG_DOWNLOAD_DIR", "folder-download"),
            ("XDG_MUSIC_DIR", "folder-music"), ("XDG_PICTURES_DIR", "folder-pictures"), ("XDG_VIDEOS_DIR", "folder-videos"),
            ("XDG_TEMPLATES_DIR", "folder-templates"), ("XDG_PUBLICSHARE_DIR", "folder-publicshare"),
        ];
        try
        {
            string config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } set ? set : Path.Combine(home, ".config");
            string file = Path.Combine(config, "user-dirs.dirs");
            if (File.Exists(file))
                foreach (string line in File.ReadLines(file))
                    foreach (var (key, icon) in kinds)
                        if (line.StartsWith(key + "=") && line[(key.Length + 1)..].Trim('"').Replace("$HOME", home).TrimEnd('/') is { Length: > 0 } dir && dir != home)
                            found[dir] = icon;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return found;
    }

    internal static bool CanThumbnail(string path) => Pictures.Contains(Path.GetExtension(path));
    internal static bool HasThumbnailEntry(string path, int px)
    {
        var file = new FileInfo(path);
        if (!file.Exists) return false;
        lock (Thumbs) return Thumbs.ContainsKey(Key(file, px));
    }

    // With the time and size, so an overwritten picture gets a new thumbnail.
    private static (string, int, long, long) Key(FileInfo file, int px) => (file.FullName, px, file.LastWriteTimeUtc.Ticks, file.Length);

    /// <summary>A picture file's thumbnail, or null when it cannot be read as one. As on Windows, <paramref name="px"/>
    /// caps the longer side, a smaller picture keeps its size, and a photo comes back turned the way it was taken.</summary>
    internal static IImage? Thumbnail(string path, int px)
    {
        IImage? made = null;
        try
        {
            var file = new FileInfo(path);
            if (!CanThumbnail(path) || !file.Exists) return null;
            var key = Key(file, px);
            lock (Thumbs) if (Thumbs.TryGetValue(key, out var known)) return known;
            try { made = Read(path, px); }
            // The decoders throw many kinds, a plain Exception among them, and nothing above this catches one.
            catch (Exception error) when (error is not OutOfMemoryException) { }
            lock (Thumbs) { if (Thumbs.Count > 400) Thumbs.Clear(); Thumbs[key] = made; }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return made;
    }

    /// <summary>A picture for a preview pane, read as <see cref="Thumbnail"/> reads one but not kept: at a pane's size
    /// a folder of them would fill the memory. Null when there is nothing to show.</summary>
    internal static IImage? Preview(string path, int px)
    {
        try { return CanThumbnail(path) && File.Exists(path) ? Read(path, px) : null; }
        catch (Exception error) when (error is not OutOfMemoryException) { return null; }
    }

    private static Avalonia.Media.Imaging.Bitmap? Read(string path, int px)
    {
        if (Path.GetExtension(path).StartsWith(".tif", StringComparison.OrdinalIgnoreCase)) return ReadTiff(File.ReadAllBytes(path), px);
        int width, height, turn;
        // The header alone, for the stored size and the way up; the pixels are read once, below.
        using (var header = SkiaSharp.SKCodec.Create(path))
        {
            if (header == null) return null;
            (width, height, turn) = (header.Info.Width, header.Info.Height, Turn(header.EncodedOrigin));
            if (!Fits(width, height, px)) return null;
        }
        using var file = File.OpenRead(path);
        var picture = width >= height
            ? Avalonia.Media.Imaging.Bitmap.DecodeToWidth(file, Math.Min(px, width))
            : Avalonia.Media.Imaging.Bitmap.DecodeToHeight(file, Math.Min(px, height));
        if (turn == 0) return picture;
        using (picture) return Turned(picture, turn);
    }

    // Avalonia throws when a long strip shrinks to less than one pixel across.
    private static bool Fits(int width, int height, int px)
    {
        int side = Math.Max(width, height);
        return side > 0 && (long)Math.Min(width, height) * Math.Min(px, side) >= side;
    }

    // The mirrored ways up are left as they are: a flipped photo reads better than a sideways one.
    private static int Turn(SkiaSharp.SKEncodedOrigin way) => way switch
    {
        SkiaSharp.SKEncodedOrigin.BottomRight => 180,
        SkiaSharp.SKEncodedOrigin.RightTop => 90,
        SkiaSharp.SKEncodedOrigin.LeftBottom => 270,
        _ => 0,
    };

    // Skia doesn't know TIFF. The kit's reader (Compat/Tiff.cs) hands over the whole picture, and it is shrunk here.
    private static Avalonia.Media.Imaging.Bitmap? ReadTiff(byte[] file, int px)
    {
        var (width, height) = KillerFamily.Compat.TiffReader.Size(file);
        if (!Fits(width, height, px) || KillerFamily.Compat.TiffReader.Read(file) is not { } stored) return null;
        int side = Math.Max(width, height), longest = Math.Min(px, side);
        using var whole = new SkiaSharp.SKBitmap(new SkiaSharp.SKImageInfo(width, height, SkiaSharp.SKColorType.Bgra8888, SkiaSharp.SKAlphaType.Unpremul));
        System.Runtime.InteropServices.Marshal.Copy(stored.Bgra, 0, whole.GetPixels(), stored.Bgra.Length);
        using var small = whole.Resize(new SkiaSharp.SKImageInfo((int)((long)width * longest / side), (int)((long)height * longest / side), SkiaSharp.SKColorType.Bgra8888, SkiaSharp.SKAlphaType.Premul),
            new SkiaSharp.SKSamplingOptions(SkiaSharp.SKFilterMode.Linear, SkiaSharp.SKMipmapMode.Linear));
        var picture = new Avalonia.Media.Imaging.Bitmap(Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul,
            small.GetPixels(), new PixelSize(small.Width, small.Height), new Vector(96, 96), small.RowBytes);
        // TIFF numbers the ways up as Exif does, which took them from it.
        int turn = Turn((SkiaSharp.SKEncodedOrigin)KillerFamily.Compat.TiffReader.Way(file));
        if (turn == 0) return picture;
        using (picture) return Turned(picture, turn);
    }

    private static Avalonia.Media.Imaging.Bitmap Turned(Avalonia.Media.Imaging.Bitmap picture, int turn)
    {
        int width = picture.PixelSize.Width, height = picture.PixelSize.Height;
        // Quarter turns only move whole pixels, so what each byte stands for does not matter here, only how many there are.
        var format = picture.Format ?? Avalonia.Platform.PixelFormat.Bgra8888;
        var bytes = format.BitsPerPixel == 8 ? SkiaSharp.SKColorType.Gray8 : SkiaSharp.SKColorType.Bgra8888;
        using var from = new SkiaSharp.SKBitmap(width, height, bytes, SkiaSharp.SKAlphaType.Premul);
        picture.CopyPixels(new PixelRect(0, 0, width, height), from.GetPixels(), from.ByteCount, from.RowBytes);
        using var to = new SkiaSharp.SKBitmap(turn == 180 ? width : height, turn == 180 ? height : width, bytes, SkiaSharp.SKAlphaType.Premul);
        using (var canvas = new SkiaSharp.SKCanvas(to))
        {
            canvas.Clear();
            canvas.Translate(to.Width / 2f, to.Height / 2f);
            canvas.RotateDegrees(turn);
            canvas.DrawBitmap(from, -width / 2f, -height / 2f);
        }
        return new(format, picture.AlphaFormat ?? Avalonia.Platform.AlphaFormat.Premul, to.GetPixels(), new PixelSize(to.Width, to.Height), picture.Dpi, to.RowBytes);
    }

    private static IImage Draw(params (string Shape, string Color)[] parts) => new DrawnPicture(parts);

    /// <summary>A picture in a 16 by 16 box. Rows ask for theirs on a worker, so the shapes are made when it first draws, on the interface's own thread.</summary>
    private sealed class DrawnPicture((string Shape, string Color)[] parts) : IImage
    {
        private List<(Geometry Shape, IBrush Fill)>? _made;
        public Size Size => new(16, 16);
        public void Draw(Avalonia.Media.DrawingContext context, Rect source, Rect target)
        {
            _made ??= [.. parts.Select(p => ((Geometry)Geometry.Parse(p.Shape), (IBrush)new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.Parse(p.Color))))];
            using var _ = context.PushTransform(Matrix.CreateScale(target.Width / 16, target.Height / 16) * Matrix.CreateTranslation(target.X, target.Y));
            foreach (var (shape, fill) in _made) context.DrawGeometry(fill, null, shape);
        }
    }
}
