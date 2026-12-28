using Avalonia.Headless;
using Avalonia.Input;
using KillerFamily.Compat;
using Xunit;
using Keyboard = System.Windows.Input.Keyboard;
using static KillerPDF.Linux.Tests.LinuxApp;

namespace KillerPDF.Linux.Tests;

/// <summary>A shortcut opens a dialog, and the key is let go while the dialog has the keyboard. The next press of it is a new one, not a repeat.</summary>
public sealed class HeldKeyTests
{
    [Fact]
    public void AKeyLetGoInADialogIsNotHeldAnymore() => Run(() =>
    {
        var window = new Avalonia.Controls.Window { Width = 300, Height = 200 };
        window.Show();
        try
        {
            window.KeyPress(Key.F, RawInputModifiers.Control, PhysicalKey.F, "f");
            Assert.False(Keyboard.Repeating);
            window.KeyPress(Key.F, RawInputModifiers.Control, PhysicalKey.F, "f");
            Assert.True(Keyboard.Repeating);   // held down, as before

            var dialog = new Avalonia.Controls.Window { Width = 200, Height = 100 };
            dialog.Show(window);
            dialog.Activate();
            Wait(1100);   // longer than a held key waits before it repeats
            dialog.Close();
            window.Activate();
            Wait(100);

            window.KeyPress(Key.F, RawInputModifiers.Control, PhysicalKey.F, "f");
            Assert.False(Keyboard.Repeating);
            window.KeyRelease(Key.F, RawInputModifiers.None, PhysicalKey.F, "f");
        }
        finally { window.Close(); }
    });

    /// <summary>The desktop sends Ctrl going down without Ctrl, and coming up still with it. Shortcuts and the keyboard map count it at once.</summary>
    [Fact]
    public void AModifierCountsFromItsPressUntilTheLastOneIsLetGo() => Run(() =>
    {
        var window = new KillerFamily.Compat.Window { Width = 300, Height = 200 };
        var seen = new List<KeyModifiers>();
        var device = new List<KeyModifiers>();
        Action<object, KeyEventArgs> look = (_, e) => { seen.Add(Keyboard.Modifiers); device.Add(e.KeyboardDevice.Modifiers); };
        window.PreviewKeyDown += look;
        window.Show();
        try
        {
            window.KeyPress(Key.LeftCtrl, RawInputModifiers.None, PhysicalKey.ControlLeft, null);
            Assert.Equal(KeyModifiers.Control, Keyboard.Modifiers);
            window.KeyPress(Key.RightCtrl, RawInputModifiers.Control, PhysicalKey.ControlRight, null);
            window.KeyRelease(Key.LeftCtrl, RawInputModifiers.Control, PhysicalKey.ControlLeft, null);
            Assert.Equal(KeyModifiers.Control, Keyboard.Modifiers);   // the other one is still down
            window.KeyRelease(Key.RightCtrl, RawInputModifiers.Control, PhysicalKey.ControlRight, null);
            Assert.Equal(KeyModifiers.None, Keyboard.Modifiers);
            Assert.Equal([KeyModifiers.Control, KeyModifiers.Control], seen);
            Assert.Equal([KeyModifiers.Control, KeyModifiers.Control], device);
        }
        finally { window.Close(); }
    });
}
