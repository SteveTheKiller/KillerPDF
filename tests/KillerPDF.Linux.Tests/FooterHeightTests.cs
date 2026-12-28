using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using KillerPDF.Services;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;

namespace KillerPDF.Linux.Tests;

/// <summary>98SE's footer is as tall as in every other app of the family. The zoom box fills its sunken field from line to line and
/// draws only its left and right side, because the field's own lines are its top and foot. The footer takes the app size as a whole.</summary>
public sealed class FooterHeightTests
{
    [Fact]
    public void TheZoomBoxFillsTheSunkenFieldOfAFooter24High() => Run(() =>
    {
        string file = Path.Combine(Folder, "footer.pdf");
        File.WriteAllBytes(file, new KillerPdf.Engine.Authoring.PdfDocumentBuilder().AddBlankPage(612, 792).Build());
        App.SetSetting("RememberChoiceLocked", "1"); App.SetSetting("WhatsNewSeen", "99"); App.SetSetting("AppScale", "1");
        var window = new Shell.MainWindow([file]) { Width = 1200, Height = 500 };
        try
        {
            window.Show();
            Wait(2000);
            ThemeManager.Apply(Theme.SE98);
            Wait(900);
            Control Named(string name) => window.GetVisualDescendants().OfType<Control>().Single(c => c.Name == name);
            Rect On(string name) { Control c = Named(name); return new Rect(Assert.NotNull(c.TranslatePoint(default, window)), Assert.NotNull(c.TranslatePoint(new Point(c.Bounds.Width, c.Bounds.Height), window))); }
            Assert.Equal(24, Named("FooterBorder").Bounds.Height);
            Assert.Equal(new Thickness(1, 0, 1, 0), Edge());
            double words = On("StatusText").Height, corner = On("FooterVersionCell").Width, grip = On("ResizeGripDots").Width;
            foreach (double size in new[] { 1, 0.7, 1.25, 1.5 })
            {
                window.ApplyAppScale(size);
                Wait(700);
                // The whole footer grows and shrinks as one piece: its height, the words at both ends and the grip.
                Assert.Equal(24 * size, Named("FooterBorder").Bounds.Height, 0.51);
                Assert.Equal(words * size, On("StatusText").Height, 1.01 * size);
                Assert.Equal(corner * size, On("FooterVersionCell").Width, 0.03 * corner * size);
                Assert.Equal(grip * size, On("ResizeGripDots").Width, 0.51);
                Rect field = On("FooterToolsViewport"), box = On("ZoomBox");   // the grid that fills the field, from line to line
                Assert.Equal(field.Top, box.Top, 0.01);
                Assert.Equal(field.Bottom, box.Bottom, 0.01);
                foreach (string name in new[] { "ZoomBox", "ZoomInBtn", "ZoomOutBtn", "PageSizeLabel" })
                    Assert.Equal(field.Center.Y, On(name).Center.Y, 0.51 * size);
            }
            window.ApplyAppScale(1);
            ThemeManager.Apply(Theme.Dark);
            Wait(900);
            Assert.Equal(20, Named("ZoomBox").Bounds.Height);
            Assert.Equal(new Thickness(1), Edge());

            Thickness Edge() => Named("ZoomBox").GetVisualDescendants().OfType<Border>().Single(b => b.Name == "Bd").BorderThickness;
        }
        finally { window.Close(); ThemeManager.Apply(Theme.Dark); }
    });
}
