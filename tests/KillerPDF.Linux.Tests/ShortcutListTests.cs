using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using KillerPDF.Services;
using KillerPDF.Shell;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;

namespace KillerPDF.Linux.Tests;

/// <summary>The list in Customize shortcuts: a shadow at the edge that has more, and the Tab key goes from row to row.</summary>
public sealed class ShortcutListTests
{
    [Theory]
    [InlineData("Dark")]
    [InlineData("Light")]
    public void TheListFadesWhereItGoesOnAndTabDoesNotStopOnIt(string theme) => Run(() =>
    {
        ThemeManager.Apply(Enum.Parse<Theme>(theme));
        App.SetSetting("RememberChoiceLocked", "1");
        App.SetSetting("WhatsNewSeen", "99");
        App.SetSetting("AppScale", "1");
        var window = new Shell.MainWindow(Array.Empty<string>());
        window.Show();
        Wait(1500);
        var dialog = new ShortcutCustomizeDialog(window, ShortcutRemap.Parse(""));
        dialog.Show();
        try
        {
            Wait(1000);
            var list = dialog.GetVisualDescendants().OfType<ScrollViewer>().First(v => v.Extent.Height > v.Viewport.Height + 100);
            bool Shows(string cue) => list.GetVisualDescendants().OfType<Border>().First(b => b.Name == cue).IsVisible;
            Assert.Equal((false, true), (Shows("TopCue"), Shows("BottomCue")));
            list.Offset = new Avalonia.Vector(0, 300);
            Wait(400);
            Assert.Equal((true, true), (Shows("TopCue"), Shows("BottomCue")));
            // An icon that does something is bare until the pointer is on it. Its style was missing here, and each stood on a gray square.
            var reset = list.GetVisualDescendants().OfType<Button>().First(b => b.Content is TextBlock);
            Assert.NotNull(reset.Theme);
            Assert.Equal(0, Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(reset.Background).Color.A);
            if (Environment.GetEnvironmentVariable("KP_LINUX_PNG_DIR") is { Length: > 0 } pictures)
                dialog.CaptureRenderedFrame()!.Save(Path.Combine(pictures, $"shortcut-list-{theme}.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            list.Offset = default;
            var stops = new HashSet<object?>();
            for (int i = 0; i < 12; i++)
            {
                dialog.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                Wait(60);
                stops.Add(dialog.FocusManager!.GetFocusedElement());
            }
            Assert.True(stops.Count > 5, $"{stops.Count} stops");
            Assert.DoesNotContain(list, stops);
        }
        finally { dialog.Close(); window.Close(); }
    });
}
