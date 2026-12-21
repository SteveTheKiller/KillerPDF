// File and folder pictures. Windows asks Explorer for them; here they come from the desktop's icon theme (IconTheme.cs),
// and the drawn ones below stand in where a desktop has no theme or no picture reader.
namespace KillerPDF.Services;

internal static class ShellIcons
{
    private static readonly HashSet<string> Pictures = new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp" };
    private static readonly Dictionary<(string, int), IImage?> Thumbs = [];
    private static readonly Lazy<IImage> Folder = new(() => Draw(
        ("M1,3 H6 L7.5,4.5 H15 V13 H1 Z", "#D9A521"), ("M1,6 H15 V13.5 H1 Z", "#FFD84A")));
    private static readonly Lazy<IImage> Page = new(() => Draw(
        ("M3,1 H10 L13,4 V15 H3 Z", "#8A9099"), ("M3.7,1.7 H9.6 V4.4 H12.3 V14.3 H3.7 Z", "#F4F6F8"), ("M5,7 H11 V7.8 H5 Z M5,9.2 H11 V10 H5 Z M5,11.4 H9 V12.2 H5 Z", "#8A9099")));
    private static readonly Lazy<IImage> Picture = new(() => Draw(
        ("M1,2.5 H15 V13.5 H1 Z", "#8A9099"), ("M1.8,3.3 H14.2 V12.7 H1.8 Z", "#BFE3FF"), ("M1.8,12.7 V10.5 L5.5,6.8 L9,10.2 L11,8.4 L14.2,11.4 V12.7 Z", "#3C9A5F"), ("M10.5,4.6 H12.5 V6.6 H10.5 Z", "#FFD84A")));
    private static readonly Lazy<IImage> Drive = new(() => Draw(
        ("M1,5 H15 V12 H1 Z", "#6C737C"), ("M1.8,5.8 H14.2 V11.2 H1.8 Z", "#C9CED4"), ("M11.2,8 H13 V9.8 H11.2 Z", "#2FB457"), ("M3,8.4 H9 V9.4 H3 Z", "#6C737C")));

    private static readonly Lazy<MimeIcons?> Types = new(MimeIcons.FromSystem);
    private static readonly Lazy<Dictionary<string, string>> Specials = new(SpecialFolders);

    internal static IImage? Small(string path, bool isFolder) => Of(path, isFolder, 16);
    internal static IImage? Large(string path, bool isFolder) => Of(path, isFolder, 32);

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
        if (path != "/" && !removable && !path.StartsWith("/mnt")) return Of(path, true, 16);
        return IconTheme.Icon(removable ? ["drive-removable-media", "drive-harddisk"] : ["drive-harddisk"], 16) ?? Drive.Value;
    }

    private static IImage? Of(string path, bool isFolder, int size)
    {
        if (isFolder)
            return IconTheme.Icon(Specials.Value.TryGetValue(path.TrimEnd('/'), out string? special) ? [special, "folder"] : ["folder"], size) ?? Folder.Value;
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
    internal static bool HasThumbnailEntry(string path, int px) { lock (Thumbs) return Thumbs.ContainsKey((path, px)); }
    internal static IImage? Thumbnail(string path, int px)
    {
        lock (Thumbs) if (Thumbs.TryGetValue((path, px), out var known)) return known;
        IImage? made = null;
        try { using var file = File.OpenRead(path); made = Avalonia.Media.Imaging.Bitmap.DecodeToWidth(file, px); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException) { }
        lock (Thumbs) { if (Thumbs.Count > 400) Thumbs.Clear(); Thumbs[(path, px)] = made; }
        return made;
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
