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

    private static ControlTheme Look(string key) => Assert.IsType<ControlTheme>(Avalonia.Application.Current?.FindResource(key));
    private static Control Part(Control of, string name) => of.GetVisualDescendants().OfType<Control>().First(c => c.Name == name);
}
