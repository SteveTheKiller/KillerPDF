using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Styling;
using Avalonia.VisualTree;
using KillerPDF.Services;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;

namespace KillerPDF.Linux.Tests;

/// <summary>98SE gives drop-downs and sliders Windows 98's own look. Their styles wait to be told that 98SE is on, and
/// nothing told them on Linux, so both kept the other themes' look.</summary>
public sealed class RetroControlTests
{
    [Theory]
    [InlineData(Theme.SE98, true)]
    [InlineData(Theme.Dark, false)]
    public void DropDownsAndSlidersHaveWindows98sParts(Theme theme, bool classic) => Run(() =>
    {
        ThemeManager.Apply(theme);
        var combo = new ComboBox { Width = 160, ItemsSource = new[] { "One", "Two" }, SelectedIndex = 0, Theme = Look("DarkComboBox") };
        var slider = new Slider { Width = 160, Maximum = 10, Value = 4, Theme = Look("ThinSlider") };
        var window = new Window { Width = 240, Height = 140, Content = new StackPanel { Spacing = 16, Margin = new(20), Children = { combo, slider } } };
        try
        {
            window.Show();
            Wait(300);
            if (Environment.GetEnvironmentVariable("KP_LINUX_PNG_DIR") is { Length: > 0 } folder)
                window.CaptureRenderedFrame()?.Save(Path.Combine(folder, $"retro-controls-{theme}.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            Assert.Equal(classic, Part(combo, "classicField").IsEffectivelyVisible);
            Assert.Equal(classic, Part(slider, "classicGroove").IsEffectivelyVisible);
        }
        finally { window.Close(); ThemeManager.Apply(Theme.Dark); }
    });

    /// <summary>The arrows on a scroll bar's buttons are 1, 3 and 5 pixels as on Windows, with no pixel half colored.</summary>
    [Theory]
    [InlineData(Avalonia.Layout.Orientation.Vertical)]
    [InlineData(Avalonia.Layout.Orientation.Horizontal)]
    public void ScrollArrowsAreTheWindowsOnes(Avalonia.Layout.Orientation way) => Run(() =>
    {
        ThemeManager.Apply(Theme.SE98);
        bool upright = way == Avalonia.Layout.Orientation.Vertical;
        var bar = new Avalonia.Controls.Primitives.ScrollBar { Orientation = way, Maximum = 100, ViewportSize = 20, Visibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Visible };
        if (upright) bar.Height = 120; else bar.Width = 120;
        var window = new Window { Width = 180, Height = 160, Content = new Canvas { Children = { bar } } };
        try
        {
            window.Show();
            Wait(300);
            using var picture = window.CaptureRenderedFrame()!;
            if (Environment.GetEnvironmentVariable("KP_LINUX_PNG_DIR") is { Length: > 0 } folder)
                picture.Save(Path.Combine(folder, $"scroll-arrows-{way}.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            using var pixels = picture.Lock();
            foreach (string name in new[] { "PART_LineUpButton", "PART_LineDownButton" })
            {
                var button = Part(bar, name);
                Assert.Equal(new Avalonia.Size(16, 16), button.Bounds.Size);
                var corner = Avalonia.VisualExtensions.TranslatePoint(button, default, window)!.Value;
                // Without the button's own lines, which take two pixels on every side.
                var inside = new uint[12, 12];
                for (int line = 0; line < 12; line++)
                    for (int along = 0; along < 12; along++)
                    {
                        int x = (int)corner.X + 2 + (upright ? along : line), y = (int)corner.Y + 2 + (upright ? line : along);
                        inside[line, along] = (uint)System.Runtime.InteropServices.Marshal.ReadInt32(pixels.Address, y * pixels.RowBytes + x * 4) & 0xFFFFFF;
                    }
                uint face = inside[0, 0];
                int[] rows = [.. Enumerable.Range(0, 12).Select(line => Enumerable.Range(0, 12).Count(along => inside[line, along] != face)).Where(count => count > 0)];
                Assert.Equal(name == "PART_LineUpButton" ? [1, 3, 5] : new[] { 5, 3, 1 }, rows);
                Assert.Equal(2, inside.Cast<uint>().Distinct().Count());
            }
        }
        finally { window.Close(); ThemeManager.Apply(Theme.Dark); }
    });

    /// <summary>The fonts that come with the app are offered for text, whether or not the computer has them.</summary>
    [Fact]
    public void TheTextToolOffersTheAppsOwnFonts() => Run(() =>
        Assert.Empty(InstalledFontCatalog.BuiltIn.Except(Shell.MainWindow.SystemFontNames)));

    private static ControlTheme Look(string key) => Assert.IsType<ControlTheme>(Avalonia.Application.Current?.FindResource(key));
    private static Control Part(Control of, string name) => of.GetVisualDescendants().OfType<Control>().First(c => c.Name == name);
}
