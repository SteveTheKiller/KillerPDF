using System.Reflection;
using System.Runtime.CompilerServices;
using Avalonia.Input.Raw;
using Avalonia.Threading;

namespace KillerFamily.Compat;

/// <summary>Keeps the keyboard with an open dialog under Wayland when somebody clicks the window it blocks. The desktop doesn't know that the
/// dialog blocks that window, so it gives the window the keyboard, and Avalonia 12 drops every key there and has no way to bring the dialog back.
/// Here the blocked window never counts as the active one, and its keys go to the dialog on top, as on Windows. Only for Wayland's windows.</summary>
internal static class WaylandDialogKeys
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic, Open = BindingFlags.Instance | BindingFlags.Public;
    // Every name is written out in place, so a native build keeps these members.
    private static readonly PropertyInfo? Sink = Type.GetType("Avalonia.Wayland.WindowBaseImpl, Avalonia.Wayland")?.GetProperty("CurrentSink", Hidden);
    private static readonly PropertyInfo? Root = Type.GetType("Avalonia.Wayland.WindowBaseImpl, Avalonia.Wayland")?.GetProperty("InputRoot", Hidden);
    private static readonly PropertyInfo? Grouper = Type.GetType("Avalonia.Wayland.WindowBaseImpl+Sink, Avalonia.Wayland")?.GetProperty("RawEventGrouper", Hidden);
    private static readonly FieldInfo? Taker = Type.GetType("Avalonia.RawEventGrouper, Avalonia.Wayland")?.GetField("_eventCallback", Hidden);
    private static readonly FieldInfo? OnTop = Type.GetType("Avalonia.Wayland.WindowImpl, Avalonia.Wayland")?.GetField("_isActivated", Hidden);
    private static readonly PropertyInfo? Activated = Type.GetType("Avalonia.Wayland.WindowBaseImpl, Avalonia.Wayland")?.GetProperty("Activated", Open);
    private static readonly PropertyInfo? Deactivated = Type.GetType("Avalonia.Wayland.WindowBaseImpl, Avalonia.Wayland")?.GetProperty("Deactivated", Open);
    private static readonly PropertyInfo? Device = typeof(RawInputEventArgs).GetProperty("Device", Open);
    private static readonly FieldInfo? For = typeof(RawInputEventArgs).GetField("<Root>k__BackingField", Hidden);

    /// <summary>The parts of Avalonia this needs and can't find, empty when all are there. tests/LinuxDialogInput fails on any.</summary>
    internal static string Missing => string.Join(", ", new (string Name, object? Part)[]
        { ("WindowBaseImpl.CurrentSink", Sink), ("WindowBaseImpl.InputRoot", Root), ("Sink.RawEventGrouper", Grouper), ("RawEventGrouper._eventCallback", Taker),
          ("WindowImpl._isActivated", OnTop), ("WindowBaseImpl.Activated", Activated), ("WindowBaseImpl.Deactivated", Deactivated),
          ("RawInputEventArgs.Device", Device), ("RawInputEventArgs.Root", For) }
        .Where(part => part.Part == null).Select(part => part.Name));

    private static readonly ConditionalWeakTable<object, Blocked> Known = [];

    /// <summary>Call once a dialog is shown.</summary>
    public static void Follow(IEnumerable<Avalonia.Controls.Window> windows)
    {
        if (Missing != "") return;
        foreach (var window in windows)
            if (window.PlatformImpl is { } shown && OnTop!.DeclaringType!.IsInstanceOfType(shown) && Over(window) != null)
                Known.GetValue(shown, _ => new Blocked(window)).Listen();
    }

    /// <summary>The dialog that has to be answered before this window can be used again.</summary>
    private static Avalonia.Controls.Window? Over(Avalonia.Controls.Window window)
    {
        Avalonia.Controls.Window? top = null;
        while (window.OwnedWindows.LastOrDefault(w => w is { IsDialog: true, IsVisible: true, PlatformImpl: not null }) is { } next) top = window = next;
        return top;
    }

    private static object? QueueOf(Avalonia.Controls.Window window) => window.PlatformImpl is { } shown && Sink!.GetValue(shown) is { } sink ? Grouper!.GetValue(sink) : null;
    private static bool HasKeyboard(Avalonia.Controls.Window window) => window.PlatformImpl is { } shown && OnTop!.GetValue(shown) is true;

    private static void Tell(PropertyInfo? what, Avalonia.Controls.Window window) { if (window.PlatformImpl is { } shown) (what!.GetValue(shown) as Action)?.Invoke(); }

    private sealed class Blocked
    {
        private readonly Avalonia.Controls.Window _window;
        private readonly Action? _activated, _deactivated;
        private Avalonia.Controls.Window? _instead;   // the dialog that counts as active while this window has the keyboard

        public Blocked(Avalonia.Controls.Window window)
        {
            _window = window;
            var shown = window.PlatformImpl!;
            (_activated, _deactivated) = (Activated!.GetValue(shown) as Action, Deactivated!.GetValue(shown) as Action);
            Activated.SetValue(shown, new Action(Gained));
            Deactivated.SetValue(shown, new Action(Lost));
        }

        /// <summary>A window that was hidden and shown again has a new queue.</summary>
        public void Listen()
        {
            if (QueueOf(_window) is not { } queue || Taker!.GetValue(queue) is not Action<RawInputEventArgs> own || own.Target is Keys) return;
            Taker.SetValue(queue, new Action<RawInputEventArgs>(new Keys(_window, own).Take));
        }

        private void Gained()
        {
            if (Over(_window) is not { } dialog) { _activated?.Invoke(); return; }
            Forget();
            _instead = dialog;
            dialog.Closed += Closed;
            if (!dialog.IsActive) Tell(Activated, dialog);
        }

        private void Lost()
        {
            if (_instead is not { } dialog) { _deactivated?.Invoke(); return; }
            Forget();
            if (dialog.IsActive && !HasKeyboard(dialog)) Tell(Deactivated, dialog);
        }

        // The desktop says nothing then, because the keyboard was here all along.
        private void Closed(object? sender, EventArgs e)
        {
            Forget();
            Dispatcher.UIThread.Post(() => { if (HasKeyboard(_window)) Gained(); });
        }

        private void Forget() { if (_instead != null) _instead.Closed -= Closed; _instead = null; }
    }

    private sealed class Keys(Avalonia.Controls.Window window, Action<RawInputEventArgs> own)
    {
        public void Take(RawInputEventArgs args)
        {
            var dialog = Device!.GetValue(args) is Avalonia.Input.IKeyboardDevice ? Over(window) : null;   // before the key can open one itself
            own(args);   // a blocked window only ends a held key here
            // A repeated key has a type of its own, and it belongs to the window that began it.
            if (args is RawKeyEventArgs && args.GetType() != typeof(RawKeyEventArgs)) return;
            if (dialog is not { IsActive: true, PlatformImpl: { } shown } || HasKeyboard(dialog) || Root!.GetValue(shown) is not { } root) return;
            if (QueueOf(dialog) is not { } queue || Taker!.GetValue(queue) is not Action<RawInputEventArgs> take) return;
            For!.SetValue(args, root);
            take(args);
        }
    }
}
