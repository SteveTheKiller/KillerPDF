// The desktop's own file and folder icons, as Explorer gives Windows' own: a file's type from shared-mime-info, its icon
// from the desktop's icon theme (the freedesktop icon theme spec), read with nothing but the files the desktop keeps.
namespace KillerPDF.Services;

/// <summary>File types and their icon names, from shared-mime-info's globs2 and generic-icons files.</summary>
internal sealed class MimeIcons
{
    private readonly List<(int Weight, string Type, string Pattern, bool Exact)> _globs = [];
    private readonly Dictionary<string, string> _generic = new(StringComparer.Ordinal);

    private MimeIcons() { }

    /// <summary>Reads globs2 lines ("weight:type:pattern[:flags]") and generic-icons lines ("type:icon").</summary>
    internal static MimeIcons Parse(IEnumerable<string> globs2, IEnumerable<string> genericIcons)
    {
        var made = new MimeIcons();
        foreach (string line in globs2)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            string[] parts = line.Split(':', 3);
            if (parts.Length < 3 || !int.TryParse(parts[0], out int weight)) continue;
            // A pattern may hold a ':' of its own, so the last field is flags only when it is nothing but flags ("cs").
            string pattern = parts[2];
            bool exact = false;
            int last = pattern.LastIndexOf(':');
            if (last >= 0 && pattern[(last + 1)..].Split(',').All(flag => flag == "cs"))
            {
                exact = true;
                pattern = pattern[..last];
            }
            made._globs.Add((weight, parts[1], pattern, exact));
        }
        foreach (string line in genericIcons)
        {
            int colon = line.IndexOf(':');
            if (colon > 0 && line[0] != '#') made._generic[line[..colon]] = line[(colon + 1)..].Trim();
        }
        return made;
    }

    /// <summary>The desktop's own, or nothing where shared-mime-info isn't installed.</summary>
    internal static MimeIcons? FromSystem() => FromFolders(IconTheme.DataFolders());

    /// <summary>
    /// The databases of every data folder together, as the shared-mime-info spec reads them: a person's own (from
    /// update-mime-database for their programs) beside the system's, and the earlier folder winning a tie.
    /// </summary>
    internal static MimeIcons? FromFolders(IEnumerable<string> folders)
    {
        MimeIcons? all = null;
        foreach (string folder in folders)
        {
            string globs = Path.Combine(folder, "mime", "globs2");
            if (!File.Exists(globs)) continue;
            try
            {
                string generic = Path.Combine(folder, "mime", "generic-icons");
                var one = Parse(File.ReadLines(globs), File.Exists(generic) ? File.ReadLines(generic) : []);
                all ??= new MimeIcons();
                all._globs.AddRange(one._globs);
                foreach (var (type, icon) in one._generic) all._generic.TryAdd(type, icon);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return all;
    }

    // A folder lists the same names over and over, and rows ask for them on every look, so each is worked out once.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, IReadOnlyList<string>> _known = new(StringComparer.Ordinal);

    /// <summary>The icon names for a file, most particular first: its type's own icon, then the generic one.</summary>
    internal IReadOnlyList<string> Names(string fileName)
    {
        if (_known.TryGetValue(fileName, out var known)) return known;
        if (_known.Count > 4096) _known.Clear();
        return _known[fileName] = Work(fileName);
    }

    private IReadOnlyList<string> Work(string fileName)
    {
        string? type = null;
        int weight = -1, length = -1;
        foreach (var glob in _globs)
            if (Matches(fileName, glob.Pattern, glob.Exact) && (glob.Weight > weight || (glob.Weight == weight && glob.Pattern.Length > length)))
                (type, weight, length) = (glob.Type, glob.Weight, glob.Pattern.Length);
        if (type == null) return ["application-x-generic"];
        string generic = _generic.TryGetValue(type, out string? named) ? named : type[..Math.Max(0, type.IndexOf('/'))] + "-x-generic";
        return [type.Replace('/', '-'), generic];
    }

    // shared-mime-info's patterns are shell globs: *, ? and [ ] classes.
    private static bool Matches(string name, string pattern, bool exactCase)
    {
        var compare = exactCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        if (pattern.StartsWith("*.") && pattern.IndexOfAny(['*', '?', '['], 1) < 0) return name.EndsWith(pattern[1..], compare);
        return Glob(name.AsSpan(), pattern.AsSpan(), exactCase);
    }

    private static bool Glob(ReadOnlySpan<char> name, ReadOnlySpan<char> pattern, bool exactCase)
    {
        while (pattern.Length > 0)
        {
            if (pattern[0] == '*')
            {
                for (int skip = 0; skip <= name.Length; skip++)
                    if (Glob(name[skip..], pattern[1..], exactCase)) return true;
                return false;
            }
            if (name.Length == 0) return false;
            int close = pattern[0] == '[' ? pattern.IndexOf(']') : -1;
            if (close > 1)
            {
                if (!InClass(name[0], pattern[1..close], exactCase)) return false;
                name = name[1..];
                pattern = pattern[(close + 1)..];
                continue;
            }
            if (pattern[0] != '?' && (exactCase ? name[0] != pattern[0] : char.ToLowerInvariant(name[0]) != char.ToLowerInvariant(pattern[0]))) return false;
            name = name[1..];
            pattern = pattern[1..];
        }
        return name.Length == 0;
    }

    // The letters of a [ ] class, with a-z ranges and ! or ^ for "none of these".
    private static bool InClass(char letter, ReadOnlySpan<char> set, bool exactCase)
    {
        bool none = set.Length > 0 && set[0] is '!' or '^';
        if (none) set = set[1..];
        char at = exactCase ? letter : char.ToLowerInvariant(letter);
        bool found = false;
        for (int i = 0; i < set.Length && !found; i++)
        {
            char low = exactCase ? set[i] : char.ToLowerInvariant(set[i]);
            if (i + 2 < set.Length && set[i + 1] == '-')
            {
                char high = exactCase ? set[i + 2] : char.ToLowerInvariant(set[i + 2]);
                found = at >= low && at <= high;
                i += 2;
            }
            else found = at == low;
        }
        return found != none;
    }
}

/// <summary>Where icon themes and shared-mime-info live, by the XDG base directory spec.</summary>
internal static partial class IconTheme
{
    private sealed record Folder(string Path, int Size, int Min, int Max, string Type, int Threshold);
    private sealed record Theme(IReadOnlyList<string> Roots, IReadOnlyList<Folder> Folders, IReadOnlyList<string> Inherits);

    private static readonly Dictionary<string, Theme?> Read = [];
    private static readonly string[] Kinds = [".png", ".svg"];
    private static readonly Dictionary<(string Theme, string Names, int Size), Avalonia.Media.IImage?> Made = [];
    private static readonly Lazy<IReadOnlyList<string>> Places = new(Roots);
    private static string? _portal;
    private static bool _watching;

    /// <summary>The desktop's icon theme: KDE's own setting, or the one the desktop portal or GTK's settings name.</summary>
    /// Rows ask for icons on every look, so the files are read again only every ten seconds, which still follows a change.
    internal static string Name
    {
        get
        {
            // One reference is read and written whole, so the listing's worker and the interface never see half of one.
            if (_name is { } known && Environment.TickCount64 - known.Read < 10_000) return known.Name;
            string name = Chosen(Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP"), _portal,
                Text(Path.Combine(Config(), "kdeglobals")), Text(Path.Combine(Config(), "gtk-3.0", "settings.ini")));
            _name = new ThemeName(name, Environment.TickCount64);
            return name;
        }
    }

    private sealed record ThemeName(string Name, long Read);
    private static volatile ThemeName? _name;
    private static volatile bool _noReader;   // gdk-pixbuf isn't there: the drawn icons stand in

    /// <summary>
    /// Which theme a desktop uses. KDE keeps its own in kdeglobals, with breeze when none is set. GNOME keeps its in
    /// dconf, which apps ask the portal for; other GTK desktops write GTK's settings.ini. Adwaita is GTK's own default.
    /// </summary>
    internal static string Chosen(string? desktop, string? portal, string? kdeglobals, string? gtk)
    {
        if (desktop?.Split(':').Any(d => d.Equals("KDE", StringComparison.OrdinalIgnoreCase)) == true)
            return Setting(kdeglobals, "Icons", "Theme") ?? "breeze";
        return portal is { Length: > 0 } ? portal : Setting(gtk, "Settings", "gtk-icon-theme-name") ?? "Adwaita";
    }

    // A key in one section of an ini file.
    private static string? Setting(string? ini, string section, string key)
    {
        if (ini == null) return null;
        bool inside = false;
        foreach (string raw in ini.Split('\n'))
        {
            string line = raw.Trim();
            if (line.StartsWith('[')) { inside = line == "[" + section + "]"; continue; }
            int eq = line.IndexOf('=');
            if (inside && eq > 0 && line[..eq].Trim() == key && line[(eq + 1)..].Trim() is { Length: > 0 } value) return value;
        }
        return null;
    }

    private static string Config() => Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } set ? set
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");

    private static string? Text(string path)
    {
        try { return System.IO.File.Exists(path) ? System.IO.File.ReadAllText(path) : null; }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    /// <summary>Asks the desktop portal for GNOME's icon theme once, at startup. Calling it again does nothing.</summary>
    internal static void Watch()
    {
        if (_watching) return;
        _watching = true;
        _ = Task.Run(async () =>
        {
            try
            {
                if (Tmds.DBus.Protocol.DBusAddress.Session is not { } address) return;
                using var bus = new Tmds.DBus.Protocol.DBusConnection(address);
                await bus.ConnectAsync();
                Tmds.DBus.Protocol.VariantValue value;
                // Portals older than version 2 have only Read, which wraps the answer once more.
                try { value = await Ask(bus, "ReadOne"); }
                catch (Tmds.DBus.Protocol.DBusErrorReplyException) { value = await Ask(bus, "Read"); }
                while (value.Type == Tmds.DBus.Protocol.VariantValueType.Variant) value = value.GetVariantValue();
                if (value.Type == Tmds.DBus.Protocol.VariantValueType.String) { _portal = value.GetString(); _name = null; }
            }
            catch (Exception e) { System.Diagnostics.Trace.WriteLine(e.Message); }   // no portal: the files decide
        });

        static Task<Tmds.DBus.Protocol.VariantValue> Ask(Tmds.DBus.Protocol.DBusConnection bus, string method)
        {
            using var writer = bus.GetMessageWriter();
            writer.WriteMethodCallHeader("org.freedesktop.portal.Desktop", "/org/freedesktop/portal/desktop", "org.freedesktop.portal.Settings", method, "ss");
            writer.WriteString("org.gnome.desktop.interface");
            writer.WriteString("icon-theme");
            return bus.CallMethodAsync(writer.CreateMessage(), static (Tmds.DBus.Protocol.Message m, object? _) => m.GetBodyReader().ReadVariantValue());
        }
    }

    /// <summary>How many screen pixels the app draws per unit, set from its window. Icons are read for that many pixels.</summary>
    internal static double Scale { get => Volatile.Read(ref _scale); set => Volatile.Write(ref _scale, value); }
    private static double _scale = 1;

    /// <summary>
    /// The desktop's picture for the first of the names it has, at a size, or null where its theme has none. It is read at
    /// the screen's own pixel size, as Windows hands out icons for its scale, so a theme's design for that size is used
    /// (Adwaita draws 16 px by hand) and nothing is stretched.
    /// </summary>
    internal static Avalonia.Media.IImage? Icon(IReadOnlyList<string> names, int size)
    {
        double scale = Math.Clamp(Scale, 1, 4);
        int pixels = (int)Math.Round(size * scale);
        var key = (Name, string.Join("|", names), pixels);
        lock (Made) if (Made.TryGetValue(key, out var known)) return known;
        var made = Find(names, pixels, key.Name, Places.Value) is { } path ? Picture(path, pixels, 96.0 * pixels / size) : null;
        // The worker and the interface can both read one icon at once; the first one kept is the one everybody gets.
        lock (Made) return Made.TryAdd(key, made) ? made : Made[key];
    }

    /// <summary>The places icon themes are kept, in the order the desktop looks.</summary>
    internal static IReadOnlyList<string> Roots() =>
        [Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".icons"), .. DataFolders().Select(d => Path.Combine(d, "icons")), "/usr/share/pixmaps"];

    /// <summary>
    /// The file for the first of the names a theme, the themes it inherits, or hicolor has, nearest the size asked for,
    /// as the freedesktop icon theme spec looks it up. Null when none of them has any.
    /// </summary>
    internal static string? Find(IReadOnlyList<string> names, int size, string theme, IReadOnlyList<string> roots)
    {
        var chain = new List<Theme>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        void Add(string name)
        {
            if (!seen.Add(name) || Load(name, roots) is not { } read) return;
            chain.Add(read);
            foreach (string parent in read.Inherits) Add(parent);
        }
        Add(theme);
        Add("hicolor");
        foreach (var read in chain)
            foreach (string name in names)
                if (Look(read, name, size) is { } found) return found;
        return null;
    }

    private static string? Look(Theme theme, string name, int size)
    {
        foreach (var folder in theme.Folders)
            if (Fits(folder, size) && File(theme, folder, name) is { } exact) return exact;
        string? nearest = null;
        int best = int.MaxValue;
        foreach (var folder in theme.Folders)
        {
            int distance = Distance(folder, size);
            if (distance < best && File(theme, folder, name) is { } found) (nearest, best) = (found, distance);
        }
        return nearest;
    }

    private static string? File(Theme theme, Folder folder, string name)
    {
        foreach (string root in theme.Roots)
            foreach (string kind in Kinds)
            {
                string at = Path.Combine(root, folder.Path, name + kind);
                if (System.IO.File.Exists(at)) return at;
            }
        return null;
    }

    private static bool Fits(Folder f, int size) => f.Type switch
    {
        "Fixed" => f.Size == size,
        "Scalable" => f.Min <= size && size <= f.Max,
        _ => f.Size - f.Threshold <= size && size <= f.Size + f.Threshold,
    };

    private static int Distance(Folder f, int size) => f.Type switch
    {
        "Fixed" => Math.Abs(f.Size - size),
        "Scalable" => size < f.Min ? f.Min - size : size > f.Max ? size - f.Max : 0,
        _ => size < f.Size - f.Threshold ? f.Size - f.Threshold - size : size > f.Size + f.Threshold ? size - f.Size - f.Threshold : 0,
    };

    /// <summary>
    /// An icon file drawn at a size, PNG or SVG alike, by gdk-pixbuf: the desktop's own picture reader, there wherever a
    /// GTK desktop is, and the same reader the file manager uses. Null where it isn't installed or can't read the file.
    /// </summary>
    internal static Avalonia.Media.Imaging.WriteableBitmap? Picture(string path, int size, double dpi = 96)
    {
        if (Decode(path, size) is not var (width, height, rgba)) return null;
        var picture = new Avalonia.Media.Imaging.WriteableBitmap(new Avalonia.PixelSize(width, height), new Avalonia.Vector(dpi, dpi),
            Avalonia.Platform.PixelFormat.Rgba8888, Avalonia.Platform.AlphaFormat.Unpremul);
        using (var to = picture.Lock())
            for (int y = 0; y < height; y++)
                System.Runtime.InteropServices.Marshal.Copy(rgba, y * width * 4, to.Address + y * to.RowBytes, width * 4);
        return picture;
    }

    /// <summary>The file read by gdk-pixbuf at a size, as rows of red, green, blue and alpha bytes.</summary>
    internal static (int Width, int Height, byte[] Rgba)? Decode(string path, int size)
    {
        if (_noReader) return null;
        IntPtr pixbuf = IntPtr.Zero, error = IntPtr.Zero;
        try
        {
            pixbuf = gdk_pixbuf_new_from_file_at_size(path, size, size, out error);
            if (pixbuf == IntPtr.Zero) return null;
            int width = gdk_pixbuf_get_width(pixbuf), height = gdk_pixbuf_get_height(pixbuf);
            int stride = gdk_pixbuf_get_rowstride(pixbuf), channels = gdk_pixbuf_get_n_channels(pixbuf);
            if (width <= 0 || height <= 0 || (channels != 3 && channels != 4)) return null;
            IntPtr from = gdk_pixbuf_get_pixels(pixbuf);
            var rgba = new byte[width * height * 4];
            var source = new byte[width * channels];
            for (int y = 0; y < height; y++)
            {
                System.Runtime.InteropServices.Marshal.Copy(from + y * stride, source, 0, source.Length);
                for (int x = 0, at = y * width * 4; x < width; x++, at += 4)
                {
                    rgba[at] = source[x * channels];
                    rgba[at + 1] = source[x * channels + 1];
                    rgba[at + 2] = source[x * channels + 2];
                    rgba[at + 3] = channels == 4 ? source[x * channels + 3] : (byte)255;
                }
            }
            return (width, height, rgba);
        }
        catch (DllNotFoundException) { _noReader = true; return null; }   // no gdk-pixbuf: the drawn icons stay
        catch (EntryPointNotFoundException) { _noReader = true; return null; }
        finally
        {
            if (pixbuf != IntPtr.Zero) g_object_unref(pixbuf);
            if (error != IntPtr.Zero) g_error_free(error);
        }
    }

    [System.Runtime.InteropServices.DllImport("libgdk_pixbuf-2.0.so.0")]
    private static extern IntPtr gdk_pixbuf_new_from_file_at_size([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPUTF8Str)] string file, int width, int height, out IntPtr error);
    [System.Runtime.InteropServices.DllImport("libgdk_pixbuf-2.0.so.0")] private static extern int gdk_pixbuf_get_width(IntPtr pixbuf);
    [System.Runtime.InteropServices.DllImport("libgdk_pixbuf-2.0.so.0")] private static extern int gdk_pixbuf_get_height(IntPtr pixbuf);
    [System.Runtime.InteropServices.DllImport("libgdk_pixbuf-2.0.so.0")] private static extern int gdk_pixbuf_get_rowstride(IntPtr pixbuf);
    [System.Runtime.InteropServices.DllImport("libgdk_pixbuf-2.0.so.0")] private static extern int gdk_pixbuf_get_n_channels(IntPtr pixbuf);
    [System.Runtime.InteropServices.DllImport("libgdk_pixbuf-2.0.so.0")] private static extern IntPtr gdk_pixbuf_get_pixels(IntPtr pixbuf);
    [System.Runtime.InteropServices.DllImport("libgobject-2.0.so.0")] private static extern void g_object_unref(IntPtr instance);
    [System.Runtime.InteropServices.DllImport("libglib-2.0.so.0")] private static extern void g_error_free(IntPtr error);

    // A theme's index.theme, read once. Its folders can be spread over several roots, and each is searched.
    private static Theme? Load(string name, IReadOnlyList<string> roots)
    {
        string key = name + "|" + string.Join("|", roots);
        lock (Read)
            if (Read.TryGetValue(key, out var known)) return known;
        var homes = roots.Select(r => Path.Combine(r, name)).Where(Directory.Exists).ToList();
        string? index = homes.Select(h => Path.Combine(h, "index.theme")).FirstOrDefault(System.IO.File.Exists);
        Theme? made = null;
        if (index != null)
        {
            try { made = Parse(System.IO.File.ReadAllLines(index), homes); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        lock (Read) Read[key] = made;
        return made;
    }

    private static Theme Parse(IEnumerable<string> lines, IReadOnlyList<string> homes)
    {
        var sections = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        Dictionary<string, string>? current = null;
        foreach (string raw in lines)
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            if (line[0] == '[' && line[^1] == ']') { sections[line[1..^1]] = current = new(StringComparer.Ordinal); continue; }
            int eq = line.IndexOf('=');
            if (current != null && eq > 0) current[line[..eq].Trim()] = line[(eq + 1)..].Trim();
        }
        var head = sections.GetValueOrDefault("Icon Theme") ?? [];
        static int Number(Dictionary<string, string> s, string key, int otherwise) => s.TryGetValue(key, out string? v) && int.TryParse(v, out int n) ? n : otherwise;
        var folders = new List<Folder>();
        foreach (string path in (head.GetValueOrDefault("Directories") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // Folders for screens drawn at twice the size (Scale=2) are left to the picture sizes that ask for them.
            if (!sections.TryGetValue(path, out var s) || Number(s, "Scale", 1) != 1) continue;
            int size = Number(s, "Size", 0);
            folders.Add(new(path, size, Number(s, "MinSize", size), Number(s, "MaxSize", size), s.GetValueOrDefault("Type") ?? "Threshold", Number(s, "Threshold", 2)));
        }
        var inherits = (head.GetValueOrDefault("Inherits") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return new(homes, folders, inherits);
    }

    internal static IEnumerable<string> DataFolders()
    {
        string? home = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        yield return string.IsNullOrEmpty(home) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share") : home;
        string? dirs = Environment.GetEnvironmentVariable("XDG_DATA_DIRS");
        foreach (string dir in (string.IsNullOrEmpty(dirs) ? "/usr/local/share:/usr/share" : dirs).Split(':', StringSplitOptions.RemoveEmptyEntries))
            yield return dir;
    }
}
