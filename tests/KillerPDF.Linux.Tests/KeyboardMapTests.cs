using System.Reflection;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using KillerPDF.Services;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;

namespace KillerPDF.Linux.Tests;

/// <summary>The F1 keyboard map without a mouse.</summary>
public sealed class KeyboardMapTests
{
    [Fact]
    public void TabStopsOnTheLitKeysAndTheLineSaysWhatTheyDo() => Run(() =>
    {
        const BindingFlags own = BindingFlags.Instance | BindingFlags.NonPublic;
        App.SetSetting("RememberChoiceLocked", "1"); App.SetSetting("WhatsNewSeen", "99"); App.SetSetting("AppScale", "1"); App.SetSetting("ShortcutView", "keyboard");
        var window = new Shell.MainWindow(Array.Empty<string>()) { Width = 1200, Height = 800 };
        try
        {
            window.Show();
            Wait(1500);
            window.KeyPressQwerty(PhysicalKey.F1, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.F1, RawInputModifiers.None);
            Wait(800);
            var board = window.GetVisualDescendants().OfType<Panel>().Single(p => p.Name == "ShortcutKeyboardHost");
            Assert.True(board.IsEffectivelyVisible);
            var line = Assert.IsAssignableFrom<TextBlock>(typeof(Shell.MainWindow).GetField("_kbDetail", own)?.GetValue(window));
            List<Border> Stops() => [.. board.GetVisualDescendants().OfType<Border>().Where(b => b.Focusable)];
            var first = Stops();
            Assert.InRange(first.Count, 5, 60);
            foreach (var key in first)
            {
                Assert.True(key.Focus(NavigationMethod.Tab));
                Assert.Contains(" :: ", line.Text);
                Assert.EndsWith(line.Text!, AutomationProperties.GetName(key));
                Assert.EndsWith(line.Text!, ControlAutomationPeer.CreatePeerForElement(key).GetName());
            }
            first[0].Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            Wait(100);
            Assert.Same(first[1], window.FocusManager!.GetFocusedElement());

            // Another layer has other lit keys, and the key with the focus keeps it, lit or not.
            typeof(Shell.MainWindow).GetMethod("SetKbLayer", own)!.Invoke(window, [KbLayer.CtrlAltShift]);
            Wait(100);
            Assert.Same(first[1], window.FocusManager!.GetFocusedElement());
            Assert.Equal(AutomationProperties.GetName(first[1]) is { Length: > 0 }, line.Text!.Contains(" :: "));
            Assert.All(Stops().Where(key => key != first[1]), key => Assert.StartsWith("CTRL+ALT+SHIFT+", AutomationProperties.GetName(key)));
        }
        finally { window.Close(); App.SetSetting("ShortcutView", "list"); }
    });
}
