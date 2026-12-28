using System.Reflection;
using Avalonia.Input;

namespace KillerFamily.Compat;

/// <summary>Tells a key's repeats from a new press, also when its release was never heard. A window that a dialog has blocked drops every
/// key, the release of the one that opened the dialog included, and a key let go in another program is never heard of at all. Such a key
/// counted as held from then on, so the next press of a shortcut that ignores repeats did nothing.</summary>
internal static class HeldKeys
{
    /// <summary>Longer than any usual wait before a held key starts to repeat.</summary>
    private const long RepeatsWithin = 1000;
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    // Every name is written out in place, so a native build keeps these members.
    private static readonly PropertyInfo? Sink = Type.GetType("Avalonia.Wayland.WindowBaseImpl, Avalonia.Wayland")?.GetProperty("CurrentSink", Hidden);
    private static readonly MethodInfo? Stop = Type.GetType("Avalonia.Wayland.WindowBaseImpl+Sink, Avalonia.Wayland")?.GetMethod("StopKeyRepeat", Hidden);

    // The keys that were down when the keyboard went to another window, and when that was. Any of them may have been let go since.
    private static readonly HashSet<Key> Unsure = [];
    private static long _since;

    /// <summary>The parts of Avalonia this needs under Wayland and can't find, empty when all are there. tests/LinuxHeldKeys fails on any.</summary>
    internal static string Missing => string.Join(", ", new (string Name, object? Part)[]
        { ("WindowBaseImpl.CurrentSink", Sink), ("Sink.StopKeyRepeat", Stop) }.Where(part => part.Part == null).Select(part => part.Name));

    /// <summary>Call once, before the first window opens.</summary>
    internal static void Start()
    {
        // Any window's change counts: a blocked one isn't told that it lost the keyboard, but the dialog is told that it has it.
        Avalonia.Controls.WindowBase.IsActiveProperty.Changed.AddClassHandler<Avalonia.Controls.WindowBase>((_, _) => KeyboardMoved());
        // Under Wayland Avalonia repeats a held key itself, and goes on behind the dialog because the release never gets there.
        Avalonia.Controls.Window.WindowOpenedEvent.AddClassHandler<Avalonia.Controls.Window>((window, _) =>
        {
            if (window.Owner is Avalonia.Controls.Window { PlatformImpl: { } owner } && Sink?.DeclaringType!.IsInstanceOfType(owner) == true
                && Sink.GetValue(owner) is { } keys) Stop?.Invoke(keys, null);
        });
    }

    /// <summary>A key went down. Whether it was down already.</summary>
    internal static bool Pressed(Key key)
    {
        // A key that is still held goes on repeating soon, and only as long as no other key is pressed, Ctrl and Shift included.
        bool still = Unsure.Contains(key) && Environment.TickCount64 - _since < RepeatsWithin;
        Unsure.Clear();
        return !Keyboard.Down.Add(key) || still;
    }

    internal static void Released(Key key)
    {
        Keyboard.Down.Remove(key);
        Unsure.Remove(key);
    }

    /// <summary>The modifiers with this key counted. X11 and Wayland both send a key with the ones from before it, so Ctrl
    /// went down without Ctrl, and came up still with it.</summary>
    internal static KeyModifiers With(KeyEventArgs e)
    {
        var (own, twin) = e.Key switch
        {
            Key.LeftCtrl => (KeyModifiers.Control, Key.RightCtrl), Key.RightCtrl => (KeyModifiers.Control, Key.LeftCtrl),
            Key.LeftShift => (KeyModifiers.Shift, Key.RightShift), Key.RightShift => (KeyModifiers.Shift, Key.LeftShift),
            Key.LeftAlt => (KeyModifiers.Alt, Key.RightAlt), Key.RightAlt => (KeyModifiers.Alt, Key.LeftAlt),
            Key.LWin => (KeyModifiers.Meta, Key.RWin), Key.RWin => (KeyModifiers.Meta, Key.LWin),
            _ => (KeyModifiers.None, Key.None),
        };
        return e.RoutedEvent != InputElement.KeyUpEvent || Keyboard.Down.Contains(twin) ? e.KeyModifiers | own : e.KeyModifiers & ~own;
    }

    private static void KeyboardMoved()
    {
        if (Keyboard.Down.Count == 0) return;
        // Ctrl, Shift and Alt don't repeat, so the next one is always a new press.
        foreach (var key in Keyboard.Down) if (!IsModifier(key)) Unsure.Add(key);
        Keyboard.Down.Clear();
        _since = Environment.TickCount64;
    }

    private static bool IsModifier(Key key) => key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin;
}
