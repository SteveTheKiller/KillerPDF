// The monitor color profiles a Linux desktop has set, as colord keeps them: GNOME's and KDE's color settings write there. Pages
// are converted to a monitor's profile as Windows converts them to the profile Windows has for that monitor.
using Avalonia.Threading;
using Tmds.DBus.Protocol;

namespace KillerPDF;

internal static class DisplayProfiles
{
    private const string Colord = "org.freedesktop.ColorManager", ColordPath = "/org/freedesktop/ColorManager";
    private const string DeviceInterface = Colord + ".Device", ProfileInterface = Colord + ".Profile";
    private static bool _watching;
    private static int _reading;

    /// <summary>Each monitor's default profile file, by its output name, such as DP-1. Empty until colord answers, and where there is none.</summary>
    internal static IReadOnlyDictionary<string, string> Files { get; private set; } = new Dictionary<string, string>();

    /// <summary>Counts the changes, so a display observation made before one is known to be stale.</summary>
    internal static long Generation { get; private set; }

    /// <summary>Raised on the UI thread when a monitor's profile changes.</summary>
    internal static event Action? Changed;

    /// <summary>Reads the profiles once and again whenever colord says a monitor or a profile changed.</summary>
    internal static void Watch()
    {
        if (_watching) return;
        _watching = true;
        _ = Task.Run(Listen);
    }

    private static async Task Listen()
    {
        try
        {
            if (DBusAddress.System is not { } address) return;
            var bus = new DBusConnection(address);   // for as long as the app runs
            await bus.ConnectAsync();
            foreach (string member in new[] { "Changed", "DeviceAdded", "DeviceRemoved", "DeviceChanged", "ProfileChanged" })
                await bus.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Sender = Colord, Interface = Colord, Member = member },
                    static (Message _, object? _) => true, (Notification<bool> change) => Task.Run(() => Read(bus)), emitOnCapturedContext: false);
            await Read(bus);
        }
        catch (Exception e) when (e is DBusExceptionBase or IOException or System.Net.Sockets.SocketException or InvalidOperationException)
        {
            System.Diagnostics.Trace.WriteLine(e.Message);
        }
    }

    // One reading at a time; a change that comes in during one is read by the next.
    private static async Task Read(DBusConnection bus)
    {
        if (Interlocked.Exchange(ref _reading, 1) != 0) return;
        try
        {
            var files = new Dictionary<string, string>(StringComparer.Ordinal);
            var devices = await bus.CallMethodAsync(Call(bus, Colord, ColordPath, Colord, "GetDevicesByKind", "s", "display"),
                static (Message message, object? _) => message.GetBodyReader().ReadArrayOfObjectPath());
            foreach (var device in devices)
            {
                var metadata = await Property(bus, device.ToString(), DeviceInterface, "Metadata",
                    static (Message message, object? _) =>
                    {
                        var value = message.GetBodyReader().ReadVariantValue();
                        while (value.Type == VariantValueType.Variant) value = value.GetVariantValue();
                        return value.GetDictionary<string, string>();
                    });
                if (!metadata.TryGetValue("XRANDR_name", out string? output) || output.Length == 0) continue;
                var profiles = await Property(bus, device.ToString(), DeviceInterface, "Profiles",
                    static (Message message, object? _) => { var reader = message.GetBodyReader(); reader.ReadSignature("ao"); return reader.ReadArrayOfObjectPath(); });
                if (profiles.Length == 0) continue;   // colord lists the default first
                string file = await Property(bus, profiles[0].ToString(), ProfileInterface, "Filename",
                    static (Message message, object? _) => { var reader = message.GetBodyReader(); reader.ReadSignature("s"); return reader.ReadString(); });
                if (file.Length > 0 && File.Exists(file)) files[output] = file;
            }
            Dispatcher.UIThread.Post(() =>
            {
                if (files.Count == Files.Count && files.All(pair => Files.TryGetValue(pair.Key, out string? was) && was == pair.Value)) return;
                Files = files;
                Generation++;
                Changed?.Invoke();
            });
        }
        catch (Exception e) when (e is DBusExceptionBase or IOException or System.Net.Sockets.SocketException or InvalidOperationException
            or ArgumentException or InvalidCastException)
        {
            System.Diagnostics.Trace.WriteLine(e.Message);
        }
        finally { Volatile.Write(ref _reading, 0); }
    }

    private static Task<T> Property<T>(DBusConnection bus, string path, string interfaceName, string name, MessageValueReader<T> read)
        => bus.CallMethodAsync(Call(bus, Colord, path, "org.freedesktop.DBus.Properties", "Get", "ss", interfaceName, name), read);

    private static MessageBuffer Call(DBusConnection bus, string destination, string path, string interfaceName, string method,
        string signature, params string[] arguments)
    {
        using var writer = bus.GetMessageWriter();
        writer.WriteMethodCallHeader(destination, path, interfaceName, method, signature);
        foreach (string argument in arguments) writer.WriteString(argument);
        return writer.CreateMessage();
    }
}
