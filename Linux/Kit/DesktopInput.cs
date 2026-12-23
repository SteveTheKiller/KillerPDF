namespace KillerFamily.Accessibility;

/// <summary>
/// The wheel and drag settings people set on their desktop, as WPF reads Windows' own (SystemParameters). KDE keeps
/// them in kdeglobals, GTK desktops their drag threshold in GTK's settings.ini. With nothing set, Windows' defaults.
/// </summary>
public static class DesktopInput
{
    private static ((int WheelLines, double DragDistance) Values, long Read) _last = ((3, 4), -10_000);

    /// <summary>The current settings. The files are read again at most every ten seconds, which still follows a change.</summary>
    public static (int WheelLines, double DragDistance) Current
    {
        get
        {
            var (values, read) = _last;
            if (Environment.TickCount64 - read < 10_000) return values;
            string config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } set ? set
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
            values = Read(Text(Path.Combine(config, "kdeglobals")), Text(Path.Combine(config, "gtk-3.0", "settings.ini")));
            _last = (values, Environment.TickCount64);
            return values;
        }
    }

    /// <summary>The settings from KDE's kdeglobals and GTK's settings.ini, either of which may be missing.</summary>
    public static (int WheelLines, double DragDistance) Read(string? kdeglobals, string? gtk)
    {
        int lines = Number(kdeglobals, "KDE", "WheelScrollLines") is { } l and > 0 and <= 100 ? l : 3;
        int drag = Number(kdeglobals, "KDE", "StartDragDist") ?? Number(gtk, "Settings", "gtk-dnd-drag-threshold") ?? 4;
        return (lines, drag is > 0 and <= 100 ? drag : 4);
    }

    private static int? Number(string? ini, string section, string key)
    {
        if (ini == null) return null;
        bool inside = false;
        foreach (string raw in ini.Split('\n'))
        {
            string line = raw.Trim();
            if (line.StartsWith('[')) { inside = line == "[" + section + "]"; continue; }
            int eq = line.IndexOf('=');
            if (inside && eq > 0 && line[..eq].Trim() == key)
                return int.TryParse(line[(eq + 1)..].Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int value) ? value : null;
        }
        return null;
    }

    private static string? Text(string path)
    {
        try { return File.Exists(path) ? File.ReadAllText(path) : null; }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }
}
