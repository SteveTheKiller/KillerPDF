using Avalonia.Platform;
using Avalonia.Threading;
using Tmds.DBus.Protocol;

namespace KillerFamily.Shell;

/// <summary>
/// An app's icon in the desktop's tray, with an Open and an Exit row and the app's own rows between them. It is made once and stays until the app ends:
/// Ubuntu's tray keeps showing an icon that was taken back, so a new one for each time the window goes away piles up.
/// When the app hides in the tray, and whether the desktop has one at all, is the app's own business.
/// </summary>
/// <param name="enabled">Whether the app's own row with this index can be used now. A row that can't keeps its place, dimmed.</param>
/// <param name="openKeys">The Open row's shortcut, as the Windows tray card shows it, or null for none.</param>
/// <param name="rowKeys">The app's own rows' shortcuts, by index, the same way.</param>
/// <param name="openGlyph">The Killer Icons glyph beside the Open row, the one its tile has on the Windows tray card. Null for no picture.</param>
/// <param name="exitGlyph">The glyph beside the Exit row.</param>
/// <param name="rowGlyphs">The app's own rows' glyphs, by index. Each is asked again whenever the rows are, so Record can become Stop.</param>
/// <param name="tip">The icon's tooltip, asked again whenever the rows are. Null for the app's name.</param>
/// <param name="click">What a click on the icon itself does, or null to open the app.</param>
internal sealed class KeptTrayIcon(string appName, Uri picture, Action open, Action exit, IReadOnlyList<(Func<string> Text, Action Run)>? rows = null,
    Func<int, bool>? enabled = null, Func<string?>? openKeys = null, IReadOnlyList<Func<string?>?>? rowKeys = null,
    string? openGlyph = null, string? exitGlyph = null, IReadOnlyList<Func<string?>?>? rowGlyphs = null, Func<string>? tip = null, Action? click = null)
{
    /// <summary>In place of a glyph: a red dot in a ring, the kit's IconDrawing.RecordDot on the Windows tray card.</summary>
    internal const string RecordDot = "RecordDot";

    private TrayIcon? _icon;
    private readonly IReadOnlyList<(Func<string> Text, Action Run)> _rows = rows ?? [];

    private bool Usable(int item) => item == 0 || item > _rows.Count || enabled?.Invoke(item - 1) != false;

    private Avalonia.Media.Imaging.Bitmap? Picture(int item)
    {
        try
        {
            string? glyph = item == 0 ? openGlyph : item > _rows.Count ? exitGlyph
                : rowGlyphs is { } all && item - 1 < all.Count ? all[item - 1]?.Invoke() : null;
            return glyph is { Length: > 0 } ? TrayPictures.Get(glyph, Usable(item)) : null;
        }
        catch (Exception) { return null; }   // the row stays, without a picture
    }

    // The desktop went light or dark: only the pictures change.
    private void Redraw()
    {
        if (_icon?.Menu is not { } shown) return;
        foreach (var (i, row) in shown.Items.OfType<NativeMenuItem>().Index()) row.Icon = Picture(i);
    }

    // A row's shortcut for the desktop to draw beside it, the way the Windows tray card writes it under the row's name.
    private KeyGesture? Keys(int item)
    {
        var keys = item == 0 ? openKeys : item <= _rows.Count && rowKeys is { } all && item - 1 < all.Count ? all[item - 1] : null;
        // Avalonia calls the Super (Windows) key Meta; the app's hotkeys name it Super on Linux and Win on Windows.
        try { return keys?.Invoke() is { Length: > 0 } text ? KeyGesture.Parse(text.Replace("Super+", "Meta+").Replace("Win+", "Meta+")) : null; }
        catch (Exception) { return null; }   // a label it can't read is left off; it never costs the tray its icon
    }

    /// <summary>Shows the icon, or brings the rows of the one that is there up to date. False when the desktop took none.</summary>
    internal bool Show(string openText, string exitText)
    {
        try
        {
            string[] texts = [openText, .. _rows.Select(r => r.Text()), exitText];
            string said = tip?.Invoke() ?? appName;
            if (_icon != null)
            {
                _icon.ToolTipText = said;
                if (_icon.Menu is { } shown)
                    foreach (var (i, row) in shown.Items.OfType<NativeMenuItem>().Index())
                    {
                        row.Header = texts[i];   // the language can have changed
                        row.IsEnabled = Usable(i);
                        row.Gesture = Keys(i);   // a shortcut can have changed
                        row.Icon = Picture(i);
                    }
                return true;
            }
            Action[] runs = [open, .. _rows.Select(r => r.Run), exit];
            var menu = new NativeMenu();
            if (openGlyph != null || exitGlyph != null || rowGlyphs != null)
            {
                TrayPictures.Changed -= Redraw;
                TrayPictures.Changed += Redraw;
                TrayPictures.Watch();
            }
            foreach (var (text, run) in texts.Zip(runs))
            {
                var row = new NativeMenuItem(text) { IsEnabled = Usable(menu.Items.Count), Gesture = Keys(menu.Items.Count), Icon = Picture(menu.Items.Count) };
                row.Click += (_, _) => run();
                menu.Items.Add(row);
            }
            using var file = AssetLoader.Open(picture);
            _icon = new TrayIcon { Icon = new WindowIcon(file), ToolTipText = said, Menu = menu };
            _icon.Clicked += (_, _) => (click ?? open)();
            TrayIcon.SetIcons(Application.Current!, [_icon]);   // it reaches the desktop only as the application's own icon
            return true;
        }
        catch { Remove(); return false; }   // no session bus
    }

    /// <summary>For the end of the app only.</summary>
    internal void Remove()
    {
        TrayPictures.Changed -= Redraw;
        var icon = _icon;
        _icon = null;
        if (icon == null) return;
        Application.Current?.ClearValue(TrayIcon.IconsProperty);
        icon.Dispose();
    }
}

/// <summary>
/// The pictures beside the tray menu's rows, drawn from the Killer Icons font (App.axaml's KillerIcons). The desktop draws the
/// menu in its own colors and can't recolor a picture, so these follow what the desktop portal says of light and dark. A desktop
/// that says nothing can have either kind of menu, so it gets a gray that reads on both.
/// </summary>
internal static class TrayPictures
{
    // A menu shows these at 16 pixels, or 32 at 200%: a whole fraction of this size keeps the lines sharp at both.
    private const int Size = 64;
    private const string Portal = "org.freedesktop.portal.Desktop", PortalPath = "/org/freedesktop/portal/desktop";
    private const string Settings = "org.freedesktop.portal.Settings", Appearance = "org.freedesktop.appearance", Key = "color-scheme";
    private static readonly Dictionary<(string Glyph, uint Scheme, bool Usable), Avalonia.Media.Imaging.Bitmap?> Made = [];
    private static uint _scheme;   // as the portal gives it: 1 dark, 2 light, 0 no preference
    private static bool _watching;
    private static int _asked;   // how many times the portal was asked

    /// <summary>Raised on the UI thread when the pictures' color changes.</summary>
    internal static event Action? Changed;

    /// <summary>The glyph as a picture, fainter for a row that can't be used, or null when it can't be made. The same one is given
    /// every time, because a desktop closes an open menu when a row's picture is replaced.</summary>
    internal static Avalonia.Media.Imaging.Bitmap? Get(string glyph, bool usable)
    {
        var wanted = (glyph, _scheme, usable);
        if (Made.TryGetValue(wanted, out var made)) return made;
        try { made = Draw(glyph, usable); }
        catch (Exception e) { System.Diagnostics.Trace.WriteLine(e.Message); }
        return Made[wanted] = made;
    }

    private static Avalonia.Media.Imaging.Bitmap? Draw(string glyph, bool usable)
    {
        if (Application.Current?.TryFindResource("KillerIcons", out object? found) != true || found is not FontFamily family
            || !FontManager.Current.TryGetGlyphTypeface(new Avalonia.Media.Typeface(family), out var font) || font.FamilyName != family.Name) return null;
        bool record = glyph == KeptTrayIcon.RecordDot;
        ushort index = record ? (ushort)0 : font.CharacterToGlyphMap.GetGlyph(char.ConvertToUtf32(glyph, 0));
        if (index == 0 && !record) return null;   // the font has no such glyph
        var ink = _scheme switch { 1 => Color.FromRgb(0xF2, 0xF2, 0xF2), 2 => Color.FromRgb(0x2B, 0x2B, 0x2B), _ => Color.FromRgb(0x89, 0x89, 0x89) };
        // MATE's own tray doesn't shrink a picture, so at 64 pixels the menu would be too tall for the screen.
        int size = (Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? "").Split(':').Contains("MATE") ? 16 : Size;
        var picture = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(size, size));
        using (var drawing = picture.CreateDrawingContext())
        if (record)
        {
            // The same measures as the kit's own drawing: a ring as thick as a glyph's line, and a dot 10 of the 16 wide.
            // The bright red reads on a dark menu and on a light one, so a desktop that says nothing gets it too.
            var red = _scheme == 2 ? Color.FromRgb(0xD4, 0, 0) : Color.FromRgb(0xFF, 0x3B, 0x30);
            double line = size / 16.0, half = size / 2.0, shown = usable ? 1 : 0.45;
            drawing.DrawEllipse(null, new Avalonia.Media.Pen(new SolidColorBrush(ink, shown), line), new Point(half, half), half - line / 2, half - line / 2);
            drawing.DrawEllipse(new SolidColorBrush(red, shown), null, new Point(half, half), 5 * line, 5 * line);
        }
        else
        {
            var run = new Avalonia.Media.GlyphRun(font, size, glyph.AsMemory(), [index], new Point(0, size));   // the font sits on its baseline
            drawing.DrawGeometry(new SolidColorBrush(ink, usable ? 1 : 0.45), null, run.BuildGeometry());
        }
        // Avalonia encodes the picture while it answers the desktop, where a failure would cost the whole menu. Try it here first.
        new WindowIcon(picture).Save(Stream.Null);
        return picture;
    }

    /// <summary>Asks the portal now and again after every change it signals. Calling this again does nothing.</summary>
    internal static void Watch()
    {
        if (_watching || !OperatingSystem.IsLinux()) return;
        _watching = true;
        _ = Task.Run(Listen);
    }

    /// <summary>What the portal says of light and dark. Avalonia's own answer takes "no preference" for light.</summary>
    internal static void Heard(uint scheme)
    {
        if (scheme > 2) scheme = 0;
        if (_scheme == scheme) return;
        _scheme = scheme;
        Changed?.Invoke();
    }

    /// <summary>"No preference" on GNOME still means one color: its shell draws a light menu in Ubuntu's session and the classic
    /// one, and a dark menu in its own. Any other desktop that has none stays at 0.</summary>
    internal static uint Settled(uint scheme, string? desktop)
    {
        string[] names = scheme == 0 ? (desktop ?? "").Split(':') : [];
        return names.Contains("ubuntu") || names.Contains("GNOME-Classic") ? 2 : names.Contains("GNOME") ? 1 : scheme;
    }

    private static async Task Listen()
    {
        string? desktop = Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP");
        try
        {
            if (DBusAddress.Session is not { } address) return;
            var bus = new DBusConnection(address);   // for as long as the app runs
            await bus.ConnectAsync();
            await bus.AddMatchAsync(
                new MatchRule { Type = MessageType.Signal, Interface = Settings, Member = "SettingChanged", Path = PortalPath, Arg0 = Appearance },
                static (Message message, object? _) =>
                {
                    var reader = message.GetBodyReader();
                    reader.ReadString();
                    return reader.ReadString() == Key ? Scheme(reader.ReadVariantValue()) : (uint?)null;
                },
                (Notification<uint?> change) => { if (change.HasValue && change.Value is uint said) _ = Ask(bus, said); },
                emitOnCapturedContext: false);
            await Ask(bus, null);
        }
        catch (Exception e) when (Expected(e))
        {
            System.Diagnostics.Trace.WriteLine(e.Message);   // no portal: the gray stays
        }

        // What the portal answers counts, not what its signal said. It passes on the signals of every backend it has, and on Plasma
        // the GTK one says "no preference" right after KDE's says light. Its answer is the one of the desktop's own backend.
        async Task Ask(DBusConnection bus, uint? said)
        {
            int turn = Interlocked.Increment(ref _asked);
            uint now;
            try
            {
                try { now = await bus.CallMethodAsync(Read(bus, "ReadOne"), static (Message message, object? _) => Scheme(message.GetBodyReader().ReadVariantValue())); }
                catch (DBusErrorReplyException)
                {
                    // Portals older than version 2 have only Read, which wraps the value in one more variant.
                    now = await bus.CallMethodAsync(Read(bus, "Read"), static (Message message, object? _) => Scheme(message.GetBodyReader().ReadVariantValue()));
                }
            }
            catch (Exception e) when (said.HasValue && Expected(e)) { now = said.Value; }   // it can't be asked, so its signal has to do
            // Signals come in bunches, and only the last question has the latest answer.
            if (turn == Volatile.Read(ref _asked)) Dispatcher.UIThread.Post(() => Heard(Settled(now, desktop)));
        }

        static bool Expected(Exception e) => e is DBusExceptionBase or IOException or System.Net.Sockets.SocketException or InvalidOperationException;

        static MessageBuffer Read(DBusConnection bus, string method)
        {
            using var writer = bus.GetMessageWriter();
            writer.WriteMethodCallHeader(Portal, PortalPath, Settings, method, "ss");
            writer.WriteString(Appearance);
            writer.WriteString(Key);
            return writer.CreateMessage();
        }

        static uint Scheme(VariantValue value)
        {
            while (value.Type == VariantValueType.Variant) value = value.GetVariantValue();
            return value.Type == VariantValueType.UInt32 ? value.GetUInt32() : 0;
        }
    }
}
