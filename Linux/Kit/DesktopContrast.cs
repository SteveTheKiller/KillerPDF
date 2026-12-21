using Avalonia.Threading;
using Tmds.DBus.Protocol;

namespace KillerFamily.Accessibility;

/// <summary>
/// Whether the desktop asks for high contrast, as GNOME and KDE tell apps through the desktop portal's appearance settings.
/// Linux desktops give no contrast palette the way Windows does, so the app shows its own Black theme while this is on.
/// It reads as off until the portal answers, and stays off where there is no portal.
/// </summary>
public static class DesktopContrast
{
    private const string Portal = "org.freedesktop.portal.Desktop", PortalPath = "/org/freedesktop/portal/desktop";
    private const string Settings = "org.freedesktop.portal.Settings", Appearance = "org.freedesktop.appearance", Key = "contrast";
    private static bool _watching;

    /// <summary>True while the desktop asks for high contrast.</summary>
    public static bool High { get; private set; }

    /// <summary>Raised on the UI thread when <see cref="High"/> changes.</summary>
    public static event Action? Changed;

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
            var bus = new DBusConnection(address);   // for as long as the app runs
            await bus.ConnectAsync();
            await bus.AddMatchAsync(
                new MatchRule { Type = MessageType.Signal, Interface = Settings, Member = "SettingChanged", Path = PortalPath, Arg0 = Appearance },
                static (Message message, object? _) =>
                {
                    var reader = message.GetBodyReader();
                    reader.ReadString();
                    return reader.ReadString() == Key ? IsHigh(reader.ReadVariantValue()) : (bool?)null;
                },
                static (Notification<bool?> change) => { if (change.HasValue && change.Value is bool high) Dispatcher.UIThread.Post(() => Set(high)); },
                emitOnCapturedContext: false);
            bool high;
            try { high = await bus.CallMethodAsync(Read(bus, "ReadOne"), static (Message message, object? _) => IsHigh(message.GetBodyReader().ReadVariantValue())); }
            catch (DBusErrorReplyException)
            {
                // Portals older than version 2 have only Read, which wraps the value in one more variant.
                high = await bus.CallMethodAsync(Read(bus, "Read"), static (Message message, object? _) => IsHigh(message.GetBodyReader().ReadVariantValue()));
            }
            Dispatcher.UIThread.Post(() => Set(high));
        }
        catch (Exception e) when (e is DBusExceptionBase or IOException or System.Net.Sockets.SocketException or InvalidOperationException)
        {
            System.Diagnostics.Trace.WriteLine(e.Message);
        }

        static MessageBuffer Read(DBusConnection bus, string method)
        {
            using var writer = bus.GetMessageWriter();
            writer.WriteMethodCallHeader(Portal, PortalPath, Settings, method, "ss");
            writer.WriteString(Appearance);
            writer.WriteString(Key);
            return writer.CreateMessage();
        }
    }

    // 1 is high contrast, 0 is none.
    private static bool IsHigh(VariantValue value)
    {
        while (value.Type == VariantValueType.Variant) value = value.GetVariantValue();
        return value.Type == VariantValueType.UInt32 && value.GetUInt32() == 1;
    }

    private static void Set(bool high)
    {
        if (High == high) return;
        High = high;
        Changed?.Invoke();
    }
}
