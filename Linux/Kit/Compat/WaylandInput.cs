using System.Reflection;
using Avalonia.Threading;

namespace KillerFamily.Compat;

/// <summary>Keeps mouse and keyboard going under Wayland while code waits inside a click or a key, as an open dialog does. Avalonia 12
/// hands input on one event at a time and only asks for its next round when its queue was empty. The event that opens a dialog doesn't
/// come back until the dialog closes, so one more event waiting behind it, a mouse on the move is enough, left the queue full with
/// nobody emptying it, and the app never took another click or key. X11 has a queue of its own and doesn't need this.</summary>
public static class WaylandInput
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    // Every name is written out in place, so a native build keeps these members.
    private static readonly PropertyInfo? Sink = Type.GetType("Avalonia.Wayland.WindowBaseImpl, Avalonia.Wayland")?.GetProperty("CurrentSink", Hidden);
    private static readonly PropertyInfo? Grouper = Type.GetType("Avalonia.Wayland.WindowBaseImpl+Sink, Avalonia.Wayland")?.GetProperty("RawEventGrouper", Hidden);
    private static readonly FieldInfo? Queue = Type.GetType("Avalonia.RawEventGrouper, Avalonia.Wayland")?.GetField("_queue", Hidden);
    private static readonly FieldInfo? Round = Type.GetType("Avalonia.AutomaticRawEventGrouperDispatchQueue, Avalonia.Wayland")?.GetField("_dispatchFromQueue", Hidden);

    /// <summary>The parts of Avalonia this needs and can't find, empty when all are there. tests/LinuxDialogInput fails on any.</summary>
    internal static string Missing => string.Join(", ", new (string Name, object? Part)[]
        { ("WindowBaseImpl.CurrentSink", Sink), ("Sink.RawEventGrouper", Grouper), ("RawEventGrouper._queue", Queue), ("DispatchQueue._dispatchFromQueue", Round) }
        .Where(part => part.Part == null).Select(part => part.Name));

    /// <summary>Call right before code that runs in an input event waits with a dispatcher frame, once the window it waits for is shown.</summary>
    public static void KeepRunning()
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is not Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime app) return;
        WaylandDialogKeys.Follow(app.Windows);
        // Every window shares the one queue, so any that is shown will do.
        foreach (var window in app.Windows)
            if (window.PlatformImpl is { } shown && Sink?.DeclaringType!.IsInstanceOfType(shown) == true && Sink.GetValue(shown) is { } sink
                && Grouper?.GetValue(sink) is { } grouper && Queue?.GetValue(grouper) is { } queue)
            {
                Wake(queue);
                return;
            }
    }

    internal static void Wake(object queue)
    {
        if (Round?.DeclaringType!.IsInstanceOfType(queue) == true && Round.GetValue(queue) is Action round) Dispatcher.UIThread.Post(round, DispatcherPriority.Input);
    }
}
