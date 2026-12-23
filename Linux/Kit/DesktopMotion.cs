using Avalonia.Threading;
using Tmds.DBus.Protocol;

namespace KillerFamily.Accessibility;

/// <summary>
/// Whether the desktop has animations turned off, as GNOME (enable-animations) and KDE (AnimationDurationFactor 0) tell
/// apps through the desktop portal's settings. It stands in for Windows' animation effects switch, so motion that starts on
/// its own keeps still while this is on. It reads as off until the portal answers, and stays off where there is no portal.
/// </summary>
public static class DesktopMotion
{
    private const string Portal = "org.freedesktop.portal.Desktop", PortalPath = "/org/freedesktop/portal/desktop";
    private const string Settings = "org.freedesktop.portal.Settings";
    private const string Gnome = "org.gnome.desktop.interface", GnomeKey = "enable-animations";
    private const string Kde = "org.kde.kdeglobals.KDE", KdeKey = "AnimationDurationFactor";
    private static bool _watching;
    private static DBusConnection? _bus;   // kept for as long as the app runs, so its signals keep coming
    // Each source keeps its own answer: a GTK portal on a KDE desktop answers GNOME's key with its default, animations on,
    // and that must not hide KDE's switch.
    private static bool _gnome, _kde;

    /// <summary>True while the desktop asks for less motion.</summary>
    public static bool Reduced { get; private set; }

    /// <summary>Asks the portal once and hears of every change after. Calling it again does nothing.</summary>
    public static void Watch()
    {
        if (_watching) return;
        _watching = true;
        _ = Task.Run(Listen);
    }

    private static async Task Listen()
    {
        try
        {
            if (DBusAddress.Session is not { } address) return;
            var bus = _bus = new DBusConnection(address);
            await bus.ConnectAsync();
            foreach (var group in new[] { Gnome, Kde })
                await bus.AddMatchAsync(
                    new MatchRule { Type = MessageType.Signal, Interface = Settings, Member = "SettingChanged", Path = PortalPath, Arg0 = group },
                    static (Message message, object? _) =>
                    {
                        var reader = message.GetBodyReader();
                        return (reader.ReadString(), reader.ReadString(), reader.ReadVariantValue());
                    },
                    static (Notification<(string Group, string Key, VariantValue Value)> change) =>
                    {
                        if (change.HasValue) { var (group, key, value) = change.Value; Dispatcher.UIThread.Post(() => Heard(group, key, value)); }
                    },
                    emitOnCapturedContext: false);
            foreach (var (group, key) in new[] { (Gnome, GnomeKey), (Kde, KdeKey) })
            {
                VariantValue? value = null;
                try { value = await bus.CallMethodAsync(Read(bus, "ReadOne", group, key), static (Message message, object? _) => message.GetBodyReader().ReadVariantValue()); }
                catch (DBusErrorReplyException)
                {
                    // Portals older than version 2 have only Read; a desktop without the key answers with an error too.
                    try { value = await bus.CallMethodAsync(Read(bus, "Read", group, key), static (Message message, object? _) => message.GetBodyReader().ReadVariantValue()); }
                    catch (DBusErrorReplyException) { }
                }
                if (value is { } found) Dispatcher.UIThread.Post(() => Heard(group, key, found));
            }
        }
        catch (Exception e)
        {
            // Without a portal the app keeps its motion, as before it asked.
            System.Diagnostics.Trace.WriteLine(e.Message);
        }

        static MessageBuffer Read(DBusConnection bus, string method, string group, string key)
        {
            using var writer = bus.GetMessageWriter();
            writer.WriteMethodCallHeader(Portal, PortalPath, Settings, method, "ss");
            writer.WriteString(group);
            writer.WriteString(key);
            return writer.CreateMessage();
        }
    }

    /// <summary>What the portal said of one setting. GNOME says whether animations are on; KDE scales their length, and
    /// 0 is none. KDE's portal hands its settings over as text, so the factor is read as text or as a number. A value
    /// that says nothing usable changes nothing.</summary>
    internal static void Heard(string group, string key, VariantValue value)
    {
        while (value.Type == VariantValueType.Variant) value = value.GetVariantValue();
        if (group == Gnome && key == GnomeKey && value.Type == VariantValueType.Bool) _gnome = !value.GetBool();
        else if (group == Kde && key == KdeKey && Factor(value) is double factor) _kde = factor <= 0;
        else return;
        Reduced = _gnome || _kde;

        static double? Factor(VariantValue value) => value.Type switch
        {
            VariantValueType.Double => value.GetDouble(),
            VariantValueType.Int32 => value.GetInt32(),
            VariantValueType.Int64 => value.GetInt64(),
            VariantValueType.String when double.TryParse(value.GetString(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double parsed) => parsed,
            _ => null,
        };
    }

    private static void Set(bool reduced) => Reduced = reduced;
}
