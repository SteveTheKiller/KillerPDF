using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using KillerPDF.Controls;
using KillerPDF.Services;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;

namespace KillerPDF.Linux.Tests;

/// <summary>The open tab's foot curves out into the page's edge, as in the Windows window. The tab's own control cut it off at its sides.</summary>
public sealed class OpenTabFootTests
{
    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2.0)]
    public void TheFootReachesOutPastTheTabsSides(double scale) => Run(() =>
    {
        string[] files = [.. new[] { "foot one.pdf", "foot two.pdf", "foot three.pdf" }.Select(n => Path.Combine(Folder, n))];
        foreach (string file in files) File.WriteAllBytes(file, new KillerPdf.Engine.Authoring.PdfDocumentBuilder().AddBlankPage(612, 792).Build());
        App.SetSetting("RememberChoiceLocked", "1"); App.SetSetting("WhatsNewSeen", "99"); App.SetSetting("SidebarSide", "Left"); App.SetSetting("AppScale", "1");
        var window = new Shell.MainWindow(files) { Width = 1100, Height = 500 };
        try
        {
            window.Show();
            window.SetRenderScaling(scale);
            Wait(2000);
            ThemeManager.Apply(Theme.Dark);
            Wait(900);
            RetroTabBorder tab = window.GetVisualDescendants().OfType<RetroTabBorder>().First(t => t.IsEffectivelyVisible && t.BorderThickness is { Left: > 0, Top: > 0 });
            Assert.True(tab.FlareLeft && tab.FlareRight);
            Point left = Assert.NotNull(tab.TranslatePoint(new Point(0, tab.Bounds.Height), window)), right = Assert.NotNull(tab.TranslatePoint(new Point(tab.Bounds.Width, tab.Bounds.Height), window));
            using WriteableBitmap picture = Assert.IsAssignableFrom<WriteableBitmap>(window.CaptureRenderedFrame());
            foreach (double x in new[] { left.X - 0.8, right.X + 0.8 })
            {
                // Beside the tab: the dark strip halfway up, and the page's lighter color where the foot has come out to it.
                int strip = Gray(picture, x * scale, (left.Y - 14) * scale), foot = Gray(picture, x * scale, (left.Y - 2.5) * scale);
                Assert.True(foot > strip * 1.4, $"{foot} at the foot and {strip} on the strip, beside {x:0.#}.");
            }
        }
        finally { window.Close(); }
    });

    private static int Gray(WriteableBitmap picture, double x, double y)
    {
        using var pixels = picture.Lock();
        int color = System.Runtime.InteropServices.Marshal.ReadInt32(pixels.Address + (int)y * pixels.RowBytes + (int)x * 4);
        return (color & 255) + (color >> 8 & 255) + (color >> 16 & 255);
    }
}
