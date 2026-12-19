using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;

// Windows takes the key-down of Ctrl+Shift+0 for its input language switch, so only the key-up arrives.
internal static class SizeResetKeySmoke
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    [DllImport("user32.dll")] private static extern bool GetKeyboardState(byte[] state);
    [DllImport("user32.dll")] private static extern bool SetKeyboardState(byte[] state);

    internal static int Run(Window owner)
    {
        Type shell = owner.GetType();
        FieldInfo scale = shell.GetField("_appScale", Any)!;
        MethodInfo apply = shell.GetMethod("ApplyAppScale", Any)!;
        MethodInfo enable = shell.GetMethod("SetKeyboardShortcutsEnabled", Any)!;
        object remaps = shell.GetField("s_shortcutRemaps", Any)!.GetValue(null)!;
        MethodInfo parse = remaps.GetType().GetProperty("Current", Any)!.PropertyType.GetMethod("Parse", Any)!;
        void Remap(string text) => remaps.GetType().GetMethod("Save", Any)!.Invoke(remaps, [parse.Invoke(null, [text])]);
        void Expect(double expected, string what)
        {
            double size = (double)scale.GetValue(owner)!;
            if (size != expected) throw new InvalidOperationException($"{what} left the app at {size}, not {expected}.");
        }
        void Enlarge() => apply.Invoke(owner, [1.2, false]);

        Enlarge();
        Raise(owner, Keyboard.PreviewKeyUpEvent, shift: false);
        Expect(1.2, "The key-up of Ctrl+0");
        Raise(owner, Keyboard.PreviewKeyUpEvent, shift: true);
        Expect(1, "The key-up of Ctrl+Shift+0");

        Raise(owner, Keyboard.PreviewKeyDownEvent, shift: true);
        Enlarge();
        Raise(owner, Keyboard.PreviewKeyUpEvent, shift: true);
        Expect(1.2, "The key-up after a key-down that did arrive");

        // Shift or Ctrl can come up a moment before 0 does.
        void ShiftUpFirst()
        {
            Raise(owner, Keyboard.PreviewKeyDownEvent, shift: true, Key.LeftShift);
            Raise(owner, Keyboard.PreviewKeyUpEvent, shift: false);
        }
        ShiftUpFirst();
        Expect(1, "Ctrl+Shift+0 with Shift let go first");
        Enlarge();
        Raise(owner, Keyboard.PreviewKeyUpEvent, shift: false);
        Expect(1.2, "A key-up of Ctrl+0 after that");

        // The key-up of a 0 pressed here can go to another window.
        Raise(owner, Keyboard.PreviewKeyDownEvent, shift: false);
        shell.GetMethod("OnDeactivated", Any)!.Invoke(owner, [EventArgs.Empty]);
        Raise(owner, Keyboard.PreviewKeyUpEvent, shift: true);
        Expect(1, "Ctrl+Shift+0 after a 0 that was let go in another window");
        Enlarge();

        try
        {
            enable.Invoke(owner, [false]);
            Raise(owner, Keyboard.PreviewKeyUpEvent, shift: true);
            Expect(1.2, "Ctrl+Shift+0 with shortcuts off");
            ShiftUpFirst();
            Expect(1.2, "Ctrl+Shift+0 with shortcuts off and Shift let go first");
        }
        finally { enable.Invoke(owner, [true]); }
        try
        {
            Remap("CtrlShift:D0=CtrlShift:D9");
            Raise(owner, Keyboard.PreviewKeyUpEvent, shift: true);
            Expect(1.2, "Ctrl+Shift+0 with the reset moved to another key");
            ShiftUpFirst();
            Expect(1.2, "Ctrl+Shift+0 with the reset moved to another key and Shift let go first");
        }
        finally { Remap(""); }
        apply.Invoke(owner, [1.0, false]);
        Console.WriteLine("PASS size reset key: Ctrl+Shift+0 works from its key-up, once, in either release order, and follows the shortcuts switch and a moved shortcut.");
        return 0;
    }

    private static void Raise(Window owner, RoutedEvent routed, bool shift, Key key = Key.D0)
    {
        var original = new byte[256];
        GetKeyboardState(original);
        var held = new byte[256];
        held[0x11] = held[0xA2] = 0x80;   // Ctrl and left Ctrl: WPF reads the sided key
        if (shift) held[0x10] = held[0xA0] = 0x80;
        try
        {
            SetKeyboardState(held);
            owner.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(owner)!, 0, key) { RoutedEvent = routed });
        }
        finally { SetKeyboardState(original); }
    }
}
