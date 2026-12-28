using System.Reflection;
using System.Runtime.CompilerServices;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Input.TextInput;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace KillerFamily.Compat;

/// <summary>Keeps the keyboard with an open dialog under Wayland when somebody clicks the window it blocks. The desktop doesn't know that the
/// dialog blocks that window, so it gives the window the keyboard, and Avalonia 12 drops every key there and has no way to bring the dialog back.
/// Here the blocked window never counts as the active one, and its keys go to the dialog on top, as on Windows. An input method, as for Chinese,
/// also talks to the window with the keyboard, so that window tells it about the dialog's text box. Only for Wayland's windows.</summary>
/// <remarks>Where a list of characters opens is worked out (Place), because Wayland tells nobody where a window is.</remarks>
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
    private static readonly PropertyInfo? Spot = typeof(RawPointerEventArgs).GetProperty("Position", Open), Kind = typeof(RawPointerEventArgs).GetProperty("Type", Open);
    // A window's input method.
    private static readonly MethodInfo? Feature = Type.GetType("Avalonia.Wayland.WindowImpl, Avalonia.Wayland")?.GetMethod("TryGetFeature", Open, [typeof(Type)]);
    private static readonly FieldInfo? Box = Type.GetType("Avalonia.Wayland.WindowImpl+WaylandTextInputMethod, Avalonia.Wayland")?.GetField("_client", Hidden);
    private static readonly MethodInfo? SetBox = Type.GetType("Avalonia.Wayland.WindowImpl+WaylandTextInputMethod, Avalonia.Wayland")?.GetMethod("SetClient", Open);
    private static readonly MethodInfo? SetKind = Type.GetType("Avalonia.Wayland.WindowImpl+WaylandTextInputMethod, Avalonia.Wayland")?.GetMethod("SetOptions", Open);
    private static readonly MethodInfo? SetPlace = Type.GetType("Avalonia.Wayland.WindowImpl+WaylandTextInputMethod, Avalonia.Wayland")?.GetMethod("SetCursorRect", Open);
    private static readonly MethodInfo? Reset = Type.GetType("Avalonia.Wayland.WindowImpl+WaylandTextInputMethod, Avalonia.Wayland")?.GetMethod("Reset", Open);

    /// <summary>The parts of Avalonia this needs and can't find, empty when all are there. tests/LinuxDialogInput fails on any.</summary>
    internal static string Missing => string.Join(", ", new (string Name, object? Part)[]
        { ("WindowBaseImpl.CurrentSink", Sink), ("WindowBaseImpl.InputRoot", Root), ("Sink.RawEventGrouper", Grouper), ("RawEventGrouper._eventCallback", Taker),
          ("WindowImpl._isActivated", OnTop), ("WindowBaseImpl.Activated", Activated), ("WindowBaseImpl.Deactivated", Deactivated),
          ("RawInputEventArgs.Device", Device), ("RawInputEventArgs.Root", For), ("RawPointerEventArgs.Position", Spot), ("RawPointerEventArgs.Type", Kind),
          ("WindowImpl.TryGetFeature", Feature), ("WaylandTextInputMethod._client", Box),
          ("WaylandTextInputMethod.SetClient", SetBox), ("WaylandTextInputMethod.SetOptions", SetKind), ("WaylandTextInputMethod.SetCursorRect", SetPlace),
          ("WaylandTextInputMethod.Reset", Reset) }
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
    private static object? Composer(Avalonia.Controls.Window? window) => window?.PlatformImpl is { } shown ? Feature!.Invoke(shown, [typeof(ITextInputMethodImpl)]) : null;

    private static void Tell(PropertyInfo? what, Avalonia.Controls.Window window) { if (window.PlatformImpl is { } shown) (what!.GetValue(shown) as Action)?.Invoke(); }

    /// <summary>Where a dialog is in the window it blocks. A mouse that crosses from one to the other is at nearly the same spot in both: a fast
    /// one is a step further on by then, so its last step tells how far to trust what it says.</summary>
    internal sealed class Offset
    {
        private const long Crossing = 100;   // milliseconds; after more the mouse was somewhere else in between
        private const double Calm = 2, Unknown = 50;   // pixels
        private (Avalonia.Point At, long Time, double Step)? _dialog, _window;
        private (Avalonia.Vector By, double Off)? _value;

        /// <summary>What the mouse told, or the guess where it says nothing better.</summary>
        public Avalonia.Vector Or(Avalonia.Vector guess) => _value is { } known && (known.By - guess).Length > known.Off ? known.By : guess;

        public void Dialog(Avalonia.Point at, long time) =>
            (_dialog, _window) = (Next(_dialog, _window, at, time, crossed => crossed - at), null);

        public void Window(Avalonia.Point at, long time) =>
            (_dialog, _window) = (null, Next(_window, _dialog, at, time, crossed => at - crossed));

        private (Avalonia.Point, long, double) Next((Avalonia.Point At, long Time, double Step)? here, (Avalonia.Point At, long Time, double Step)? there,
            Avalonia.Point at, long time, Func<Avalonia.Point, Avalonia.Vector> by)
        {
            if (here is { } before) return (at, time, ((Avalonia.Vector)(at - before.At)).Length);
            if (there is not { } last || time - last.Time > Crossing) return (at, time, Unknown);
            // A flick may still gain speed, so it's off by up to two steps. Where it can't tell more than is known already, it changes nothing.
            var found = (By: by(last.At), Off: Math.Max(Calm, 2 * last.Step));
            if (_value is not { } known || found.Off < known.Off || (found.By - known.By).Length > found.Off + known.Off) _value = found;
            return (at, time, last.Step);
        }
    }

    private sealed class Blocked
    {
        private readonly Avalonia.Controls.Window _window;
        private readonly Action? _activated, _deactivated;
        private Avalonia.Controls.Window? _instead;   // the dialog that counts as active while this window has the keyboard
        private TextInputMethodClient? _box;          // its text box, while the input method knows it through this window
        private Avalonia.Controls.Window? _seen;      // the dialog whose place _offset has
        private Offset _offset = new();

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
            Watch();
            if (QueueOf(_window) is not { } queue || Taker!.GetValue(queue) is not Action<RawInputEventArgs> own || own.Target is Keys) return;
            Taker.SetValue(queue, new Action<RawInputEventArgs>(new Keys(_window, own, this).Take));
        }

        private void Watch()
        {
            if (Over(_window) is not { } dialog || dialog == _seen) return;
            (_seen, _offset) = (dialog, new Offset());
            // The mouse as it comes in: after somebody dragged the dialog, its own mouse events stay away.
            if (QueueOf(dialog) is not { } queue || Taker!.GetValue(queue) is not Action<RawInputEventArgs> own) return;
            var its = _offset;
            Taker.SetValue(queue, new Action<RawInputEventArgs>(e => { if (Moved(e) is { } at) its.Dialog(at, Environment.TickCount64); own(e); }));
        }

        /// <summary>The mouse is over this window.</summary>
        public void Mouse(RawInputEventArgs e) { if (Moved(e) is not { } at) return; Watch(); if (_seen is { IsVisible: true }) _offset.Window(at, Environment.TickCount64); }

        // The first report after a crossing has no time of its own, so the clock here is used.
        private static Avalonia.Point? Moved(RawInputEventArgs e) =>
            e is RawPointerEventArgs && Kind!.GetValue(e) is RawPointerEventType.Move ? (Avalonia.Point)Spot!.GetValue(e)! : null;

        private void Gained()
        {
            if (Over(_window) is not { } dialog) { _activated?.Invoke(); return; }
            Forget();
            _instead = dialog;
            dialog.Closed += Closed;
            dialog.AddHandler(InputElement.GotFocusEvent, FocusMoved, RoutingStrategies.Bubble, true);
            dialog.AddHandler(InputElement.LostFocusEvent, FocusMoved, RoutingStrategies.Bubble, true);
            if (!dialog.IsActive) Tell(Activated, dialog);
            Compose();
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

        private void Forget()
        {
            if (_instead is not { } dialog) return;
            _instead = null;
            dialog.Closed -= Closed;
            dialog.RemoveHandler(InputElement.GotFocusEvent, FocusMoved);
            dialog.RemoveHandler(InputElement.LostFocusEvent, FocusMoved);
            Compose();
        }

        // Avalonia tells the dialog's own input method about the new box right after this.
        private void FocusMoved(object? sender, RoutedEventArgs e) => Dispatcher.UIThread.Post(Compose, DispatcherPriority.Input);

        private void Compose()
        {
            var box = Composer(_instead) is { } its ? Box!.GetValue(its) as TextInputMethodClient : null;
            if (box == _box || Composer(_window) is not { } composer) return;
            if (_box != null) { _box.CursorRectangleChanged -= Place; _box.ResetRequested -= StartOver; }
            _box = box;
            if (box != null)
            {
                box.CursorRectangleChanged += Place;
                box.ResetRequested += StartOver;
                // The kind of box goes first: a password isn't composed.
                if (_instead!.FocusManager?.GetFocusedElement() is Avalonia.StyledElement focused) SetKind!.Invoke(composer, [TextInputOptions.FromStyledElement(focused)]);
            }
            SetBox!.Invoke(composer, [box]);
            Place(null, EventArgs.Empty);
        }

        private void StartOver(object? sender, EventArgs e) { if (Composer(_window) is { } composer) Reset!.Invoke(composer, null); }

        // Where the list of characters opens: by the place the mouse gave away, or, until that is known to be another one, by the place GNOME
        // gives a dialog, in the middle and a third of the way down.
        private void Place(object? sender, EventArgs e)
        {
            if (_box is not { TextViewVisual: { } text } || _instead is not { } dialog || Composer(_window) is not { } composer
                || Avalonia.VisualExtensions.TransformToVisual(text, dialog) is not { } to) return;
            var by = new Avalonia.Vector((_window.Bounds.Width - dialog.Bounds.Width) / 2, (_window.Bounds.Height - dialog.Bounds.Height) / 3);
            if (_seen == dialog) by = _offset.Or(by);
            SetPlace!.Invoke(composer, [_box.CursorRectangle.TransformToAABB(to).Translate(by)]);
        }
    }

    private sealed class Keys(Avalonia.Controls.Window window, Action<RawInputEventArgs> own, Blocked blocked)
    {
        public void Take(RawInputEventArgs args)
        {
            blocked.Mouse(args);
            var dialog = Device!.GetValue(args) is IKeyboardDevice ? Over(window) : null;   // before the key can open one itself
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
