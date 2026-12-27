using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using KillerPDF.Services;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;

namespace KillerPDF.Linux.Tests;

/// <summary>A dialog button that has the keyboard, or that Enter presses, has one frame on its own edge and corners. It was a
/// square box inside a box.</summary>
public sealed class ButtonFrameTests
{
    [Theory]
    [InlineData(Theme.Dark, false)]
    [InlineData(Theme.Light, false)]
    [InlineData(Theme.TrashPolka, false)]
    [InlineData(Theme.Dark, true)]
    [InlineData(Theme.Light, true)]
    [InlineData(Theme.TrashPolka, true)]
    public void TheFrameIsOneFrameOnTheButtonsEdge(Theme theme, bool builtInCode) => Run(() =>
    {
        ThemeManager.Apply(theme);
        Button Make(string look, bool enter = false)
        {
            if (!builtInCode) return new() { Width = 90, Height = 30, Content = "", IsDefault = enter, Theme = Assert.IsType<ControlTheme>(Avalonia.Application.Current?.FindResource(look)) };
            Button made = UiKit.Make("", accent: look == "PrimaryButton");
            (made.Width, made.Height, made.IsDefault) = (90, 30, enter);
            return made;
        }
        Button plain = Make("SurfaceButton"), marked = Make("SurfaceButton", true), focused = Make("PrimaryButton");
        var window = new Window { Width = 340, Height = 70, Background = Brushes.Black, Content = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 10, Margin = new(20), Children = { plain, marked, focused } } };
        try
        {
            window.Show();
            focused.Focus(NavigationMethod.Tab);
            Wait(300);
            using WriteableBitmap picture = Assert.IsAssignableFrom<WriteableBitmap>(window.CaptureRenderedFrame());
            if (Environment.GetEnvironmentVariable("KP_LINUX_PNG_DIR") is { Length: > 0 } folder)
                picture.Save(Path.Combine(folder, $"button-frame-{theme}{(builtInCode ? "-code" : "")}.png"), PngBitmapEncoderOptions.Default);
            foreach (int left in new[] { 120, 220 })
            {
                uint frame = At(picture, left + 20, 20);
                foreach (int x in new[] { 12, 45, 77 })
                    foreach (int y in new[] { 0, 1, 28, 29 }) Assert.Equal(frame, At(picture, left + x, 20 + y));
                foreach (int y in new[] { 8, 15, 21 })
                    foreach (int x in new[] { 0, 1, 88, 89 }) Assert.Equal(frame, At(picture, left + x, 20 + y));
                foreach (int inside in new[] { 2, 3, 4, 5 }) Assert.NotEqual(frame, At(picture, left + 20, 20 + inside));
                // Round, as the button is.
                Assert.NotEqual(frame, At(picture, left, 20));
            }
            Assert.NotEqual(At(picture, 140, 20), At(picture, 40, 20));
        }
        finally { window.Close(); ThemeManager.Apply(Theme.Dark); }
    });

    private static uint At(WriteableBitmap picture, int x, int y)
    {
        using var pixels = picture.Lock();
        return (uint)System.Runtime.InteropServices.Marshal.ReadInt32(pixels.Address, y * pixels.RowBytes + x * 4);
    }
}
