// The color picker's eyedropper. The desktop picks the color, since a Wayland program cannot see beyond its own windows, and a plain
// X11 session without a desktop portal is read directly.
using System.Runtime.InteropServices;
using Tmds.DBus.Protocol;

namespace KillerPDF.Services;

internal static partial class ScreenColor
{
    private const string Portal = "org.freedesktop.portal.Desktop", PortalPath = "/org/freedesktop/portal/desktop";

    /// <summary>The color the user clicks anywhere on screen, or null when they change their mind.</summary>
    internal static async Task<Color?> PickAsync(Window owner)
    {
        string parent = owner.TryGetPlatformHandle() is { HandleDescriptor: "XID" } window ? $"x11:{window.Handle:x}" : "";
        try { return await Task.Run(() => FromDesktop(parent)); }
        catch (Exception missing) when (missing is DBusExceptionBase or InvalidOperationException or IOException)
        {
            bool x11 = string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")) && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"));
            if (x11) return await Task.Run(FromX11);
            KillerDialog.Show(owner, LinuxText.NeedsPackage("xdg-desktop-portal", "xdg-desktop-portal", "xdg-desktop-portal", "xdg-desktop-portal"), "KillerPDF", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
    }

    private static async Task<Color?> FromDesktop(string parent)
    {
        using var bus = new DBusConnection(DBusAddress.Session ?? throw new InvalidOperationException("There is no desktop session to ask for a color."));
        await bus.ConnectAsync();
        // The answer comes as a signal on a path made from this connection's name and a word of ours, so it can be listened for before asking.
        string word = "killerpdf" + Guid.NewGuid().ToString("N");
        string answerPath = $"{PortalPath}/request/{bus.UniqueName![1..].Replace('.', '_')}/{word}";
        var answer = new TaskCompletionSource<Color?>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var listening = await bus.AddMatchAsync(
            new MatchRule { Type = MessageType.Signal, Path = answerPath, Interface = "org.freedesktop.portal.Request", Member = "Response" },
            static (Message message, object? _) =>
            {
                var reader = message.GetBodyReader();
                uint outcome = reader.ReadUInt32();
                var results = reader.ReadDictionaryOfStringToVariantValue();
                return outcome == 0 && results.TryGetValue("color", out var color)
                    ? (Picked: true, Color: Rgb(color.GetItem(0).GetDouble(), color.GetItem(1).GetDouble(), color.GetItem(2).GetDouble())) : default;
            },
            (Notification<(bool Picked, Color Color)> said) => answer.TrySetResult(said.HasValue && said.Value.Picked ? said.Value.Color : null),
            emitOnCapturedContext: false);
        await bus.CallMethodAsync(Ask());
        // The desktop can go away while it waits for the click.
        if (await Task.WhenAny(answer.Task, bus.DisconnectedAsync()) != answer.Task) return null;
        return await answer.Task;

        MessageBuffer Ask()
        {
            using var writer = bus.GetMessageWriter();
            writer.WriteMethodCallHeader(Portal, PortalPath, "org.freedesktop.portal.Screenshot", "PickColor", "sa{sv}");
            writer.WriteString(parent);
            writer.WriteDictionary(new Dictionary<string, VariantValue> { ["handle_token"] = word });
            return writer.CreateMessage();
        }
    }

    private static Color Rgb(double r, double g, double b)
    {
        static byte Byte(double part) => (byte)Math.Round(Math.Clamp(part, 0, 1) * 255);
        return Color.FromRgb(Byte(r), Byte(g), Byte(b));
    }

    private static unsafe Color? FromX11()
    {
        const int KeyPress = 2, ButtonPress = 4, Escape = 0xFF1B, Crosshair = 34, ButtonPressMask = 4, Async = 1, ZPixmap = 2;
        nint display = XOpenDisplay(0);
        if (display == 0) return null;
        try
        {
            nint root = XDefaultRootWindow(display), cross = XCreateFontCursor(display, Crosshair);
            // The click that started this can still hold the pointer for a moment.
            for (int tries = 0; XGrabPointer(display, root, 0, ButtonPressMask, Async, Async, 0, cross, 0) != 0; tries++)
            {
                if (tries == 20) return null;
                Thread.Sleep(25);
            }
            XGrabKeyboard(display, root, 0, Async, Async, 0);
            byte* happened = stackalloc byte[192];   // an XEvent
            while (true)
            {
                XNextEvent(display, happened);
                int kind = *(int*)happened, x = *(int*)(happened + 72), y = *(int*)(happened + 76), button = *(int*)(happened + 84);
                if (kind == KeyPress && XKeycodeToKeysym(display, (byte)button, 0) == Escape) return null;
                if (kind != ButtonPress) continue;
                if (button != 1) return null;
                nint picture = XGetImage(display, root, x, y, 1, 1, ~(nuint)0, ZPixmap);
                if (picture == 0) return null;
                nuint pixel = XGetPixel(picture, 0, 0);
                XDestroyImage(picture);
                return Color.FromRgb((byte)(pixel >> 16), (byte)(pixel >> 8), (byte)pixel);
            }
        }
        finally { XCloseDisplay(display); }   // lets go of the pointer and the keyboard
    }

    private const string X11 = "libX11.so.6";
    [LibraryImport(X11)] private static partial nint XOpenDisplay(nint name);
    [LibraryImport(X11)] private static partial int XCloseDisplay(nint display);
    [LibraryImport(X11)] private static partial nint XDefaultRootWindow(nint display);
    [LibraryImport(X11)] private static partial nint XCreateFontCursor(nint display, uint shape);
    [LibraryImport(X11)] private static partial int XGrabPointer(nint display, nint window, int ownerEvents, uint mask, int pointerMode, int keyboardMode, nint confineTo, nint cursor, nuint time);
    [LibraryImport(X11)] private static partial int XGrabKeyboard(nint display, nint window, int ownerEvents, int pointerMode, int keyboardMode, nuint time);
    [LibraryImport(X11)] private static unsafe partial int XNextEvent(nint display, byte* happened);
    [LibraryImport(X11)] private static partial nuint XKeycodeToKeysym(nint display, byte key, int index);
    [LibraryImport(X11)] private static partial nint XGetImage(nint display, nint drawable, int x, int y, uint width, uint height, nuint planes, int format);
    [LibraryImport(X11)] private static partial nuint XGetPixel(nint image, int x, int y);
    [LibraryImport(X11)] private static partial int XDestroyImage(nint image);
}
