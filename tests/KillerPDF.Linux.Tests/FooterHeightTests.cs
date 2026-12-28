using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using KillerPDF.Services;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;

namespace KillerPDF.Linux.Tests;

/// <summary>98SE's footer is as tall as in every other app of the family, with the zoom box inside the sunken field.</summary>
public sealed class FooterHeightTests
{
    [Fact]
    public void TheZoomBoxFitsInsideTheSunkenFieldOfAFooter24High() => Run(() =>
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
            Rect On(string name) { Control c = Named(name); return new Rect(Assert.NotNull(c.TranslatePoint(default, window)), c.Bounds.Size); }
            Assert.Equal(24, Named("FooterBorder").Bounds.Height);
            // The bevel's line is 1 px, and the ring for the keyboard needs 1 px more.
            Rect field = On("FooterDocumentControls"), inside = field.Deflate(new Thickness(1, 2)), box = On("ZoomBox");
            Assert.True(box.Top >= inside.Top && box.Bottom <= inside.Bottom, $"{box} in {inside}");
            foreach (string name in new[] { "ZoomBox", "ZoomInBtn", "ZoomOutBtn", "PageSizeLabel" })
                Assert.Equal(field.Center.Y, On(name).Center.Y, 0.51);
            ThemeManager.Apply(Theme.Dark);
            Wait(900);
            Assert.Equal(20, Named("ZoomBox").Bounds.Height);
        }
        finally { window.Close(); ThemeManager.Apply(Theme.Dark); }
    });
}
