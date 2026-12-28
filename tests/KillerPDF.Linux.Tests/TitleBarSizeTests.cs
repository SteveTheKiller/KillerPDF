using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using KillerPDF.Services;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;

namespace KillerPDF.Linux.Tests;

/// <summary>The title bar grows with the app size as one piece, the kit's way (TitleBarSize): the bar, the icon, the name, the
/// file's name and the window's buttons, which fill the bar. At 100% it is as tall as the theme has it.</summary>
public sealed class TitleBarSizeTests
{
    [Theory]
    [InlineData(Theme.SE98, 1, 22, 18)]
    [InlineData(Theme.SE98, 1.25, 28, 22)]
    [InlineData(Theme.SE98, 2, 44, 36)]
    [InlineData(Theme.SE98, 0.7, 16, 14)]
    [InlineData(Theme.Dark, 1, 29, 29)]
    [InlineData(Theme.Dark, 1.25, 36, 36)]
    [InlineData(Theme.Dark, 2, 58, 58)]
    [InlineData(Theme.Light, 2, 58, 58)]
    public void TheBarAndEverythingInItGrowWithTheAppSize(Theme theme, double size, double bar, double button) => Run(() =>
    {
        string file = Path.Combine(Folder, "title bar.pdf");
        File.WriteAllBytes(file, new KillerPdf.Engine.Authoring.PdfDocumentBuilder().AddBlankPage(612, 792).Build());
        App.SetSetting("RememberChoiceLocked", "1"); App.SetSetting("WhatsNewSeen", "99"); App.SetSetting("AppScale", "1");
        ThemeManager.Apply(theme);
        var window = new Shell.MainWindow([file]) { Width = 1200, Height = 600 };
        try
        {
            window.Show();
            Wait(1500);
            Control Named(string name) => window.GetVisualDescendants().OfType<Control>().Single(c => c.Name == name);
            Rect On(Control c) => new(Assert.NotNull(c.TranslatePoint(default, window)), Assert.NotNull(c.TranslatePoint(new Point(c.Bounds.Width, c.Bounds.Height), window)));
            Rect icon = On(Named("TitleIcon")), name = On(Named("FileNameLabel"));
            window.ApplyAppScale(size);
            Wait(900);
            Control border = Named("TitleBarBorder");
            Assert.Equal(bar, On(border).Height, 0.01);
            Rect close = On(border.GetVisualDescendants().OfType<Button>().Last(b => b.IsEffectivelyVisible));
            Assert.Equal(button, close.Height, 0.3);
            // As much of the bar over the button as under it.
            Assert.Equal(close.Top - On(border).Top, On(border).Bottom - close.Bottom, 0.3);
            Assert.Equal(icon.Height * size, On(Named("TitleIcon")).Height, 0.6);
            Assert.Equal(name.Height * size, On(Named("FileNameLabel")).Height, 1.6);
            // And back.
            window.ApplyAppScale(1);
            Wait(900);
            Assert.Equal(icon, On(Named("TitleIcon")));
            Assert.Equal(name, On(Named("FileNameLabel")));
        }
        finally { window.Close(); ThemeManager.Apply(Theme.Dark); }
    });

    /// <summary>98SE's Minimize, Maximize and Close each show a black mark on their gray face.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(1.25)]
    public void EveryWindowButtonHasItsMark(double size) => Run(() =>
    {
        App.SetSetting("RememberChoiceLocked", "1"); App.SetSetting("WhatsNewSeen", "99"); App.SetSetting("AppScale", "1");
        ThemeManager.Apply(Theme.SE98);
        var window = new Shell.MainWindow(Array.Empty<string>()) { Width = 1000, Height = 500 };
        try
        {
            window.Show();
            window.ApplyAppScale(size);
            Wait(1500);
            Control bar = window.GetVisualDescendants().OfType<Control>().Single(c => c.Name == "TitleBarBorder");
            using var picture = Assert.IsAssignableFrom<Avalonia.Media.Imaging.WriteableBitmap>(window.CaptureRenderedFrame());
            foreach (Button button in bar.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).TakeLast(3))
            {
                Point at = Assert.NotNull(button.TranslatePoint(default, window)), end = Assert.NotNull(button.TranslatePoint(new Point(button.Bounds.Width, button.Bounds.Height), window));
                int black = 0;
                using (var pixels = picture.Lock())
                    for (int y = (int)at.Y + 3; y < (int)end.Y - 3; y++)
                        for (int x = (int)at.X + 3; x < (int)end.X - 3; x++)
                            if ((System.Runtime.InteropServices.Marshal.ReadInt32(pixels.Address + y * pixels.RowBytes + x * 4) & 0xFFFFFF) == 0) black++;
                Assert.True(black >= 12, $"{black} black pixels in {button.Name}");
            }
        }
        finally { window.Close(); ThemeManager.Apply(Theme.Dark); }
    });

    /// <summary>The list under the tool search starts at its box's left side and foot and is as wide or wider, also when the box has grown.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(1.5)]
    [InlineData(2.5)]
    public void TheToolSearchListHangsFromItsBox(double size) => Run(() =>
    {
        App.SetSetting("RememberChoiceLocked", "1"); App.SetSetting("WhatsNewSeen", "99"); App.SetSetting("AppScale", "1");
        ThemeManager.Apply(Theme.Dark);
        string file = Path.Combine(Folder, "tool search.pdf");
        File.WriteAllBytes(file, new KillerPdf.Engine.Authoring.PdfDocumentBuilder().AddBlankPage(612, 792).Build());
        var window = new Shell.MainWindow([file]) { Width = 1900, Height = 1050 };
        try
        {
            window.Show();
            window.ApplyAppScale(size);
            Wait(1200);
            const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            typeof(Shell.MainWindow).GetMethod("ToggleToolSearch", Hidden)!.Invoke(window, null);
            Wait(1500);
            (Point From, Point To) Place(string field)
            {
                var part = (Control)typeof(Shell.MainWindow).GetField(field, Hidden)!.GetValue(window)!;
                var root = part.GetVisualAncestors().Last();
                return (Assert.NotNull(part.TranslatePoint(default, root)), Assert.NotNull(part.TranslatePoint(new Point(part.Bounds.Width, part.Bounds.Height), root)));
            }
            var (box, list) = (Place("_toolSearchBox"), Place("_toolSearchCard"));
            Assert.InRange(list.From.X, box.From.X - 1, box.From.X + 1);
            Assert.InRange(list.From.Y, box.To.Y - 3, box.To.Y + 1);
            Assert.True(list.To.X >= box.To.X - 1, $"list {list}, box {box}");
        }
        finally { window.Close(); }
    });
}
