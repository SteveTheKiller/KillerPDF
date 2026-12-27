using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using KillerPDF.Services;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;

namespace KillerPDF.Linux.Tests;

/// <summary>The page area's shadow lands on the footer, as in the Windows window. The document's own controls cut it off at their edge.</summary>
public sealed class PageShadowTests
{
    [Theory]
    [InlineData(Theme.Light)]
    [InlineData(Theme.Dark)]
    public void ThePagesShadowLandsOnTheFooter(Theme theme) => Run(() =>
    {
        string pdf = Path.Combine(Folder, "footer-shadow.pdf");
        File.WriteAllBytes(pdf, new KillerPdf.Engine.Authoring.PdfDocumentBuilder().AddBlankPage(612, 792).Build());
        // No question on its way in, no grain between the rows, and the tabs and the sidebar where they start.
        App.SetSetting("RememberChoiceLocked", "1"); App.SetSetting("WhatsNewSeen", "99"); App.SetSetting("FilmGrain", "0"); App.SetSetting("SidebarSide", "Left"); App.SetSetting("AppScale", "1");
        var window = new Shell.MainWindow([pdf]) { Width = 1100, Height = 700 };
        try
        {
            window.Show();
            Wait(1500);
            ThemeManager.Apply(theme);
            Wait(900);
            Control card = window.GetVisualDescendants().OfType<Control>().First(c => c.Name == "PaneBorder" && c.IsEffectivelyVisible);
            Point foot = Assert.NotNull(card.TranslatePoint(new Point(card.Bounds.Width / 2, card.Bounds.Height), window));
            using WriteableBitmap picture = Assert.IsAssignableFrom<WriteableBitmap>(window.CaptureRenderedFrame());
            // Rows below the card, each over a stretch without text: dark at the card's edge, and the footer's own color farther down.
            double Row(int below) => Enumerable.Range(0, 60).Average(x => Gray(picture, 380 + x, (int)Math.Round(foot.Y) + below));
            double plain = Row(16);
            Assert.True(Row(2) < plain * 0.95, $"{Row(2):0} two rows down, {plain:0} where the shadow has ended.");
            Assert.True(Row(2) < Row(5) && Row(5) <= plain, $"{Row(2):0}, {Row(5):0} and {plain:0} going down.");
        }
        finally { window.Close(); ThemeManager.Apply(Theme.Dark); }
    });

    private static int Gray(WriteableBitmap picture, int x, int y)
    {
        using var pixels = picture.Lock();
        int color = System.Runtime.InteropServices.Marshal.ReadInt32(pixels.Address + y * pixels.RowBytes + x * 4);
        return (color & 255) + (color >> 8 & 255) + (color >> 16 & 255);
    }
}
