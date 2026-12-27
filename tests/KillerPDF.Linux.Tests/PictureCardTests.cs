using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using KillerFamily.Controls;
using KillerPDF.Services;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;

namespace KillerPDF.Linux.Tests;

/// <summary>A picture's right-click card opens, and its two flip tiles and Upside Down show the kit's drawn icons.</summary>
public sealed class PictureCardTests
{
    private const string OneDot = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";

    [Fact]
    public void TheCardOpensWithAMirrorIconOnEachFlip() => Run(() =>
    {
        string pdf = Path.Combine(Folder, "picture card.pdf");
        File.WriteAllBytes(pdf, new KillerPdf.Engine.Authoring.PdfDocumentBuilder().AddBlankPage(612, 792).Build());
        App.SetSetting("RememberChoiceLocked", "1"); App.SetSetting("WhatsNewSeen", "99"); App.SetSetting("AppScale", "1");
        var window = new Shell.MainWindow([pdf]) { Width = 1100, Height = 800 };
        try
        {
            window.Show();
            Wait(1500);
            const BindingFlags own = BindingFlags.Instance | BindingFlags.NonPublic;
            var menu = Assert.IsAssignableFrom<ContextMenu>(typeof(Shell.MainWindow).GetField("_ctxMenu", own)?.GetValue(window));
            menu.Items.Clear();
            var add = Assert.IsAssignableFrom<MethodInfo>(typeof(Shell.MainWindow).GetMethod("AddPictureCard", own));
            add.Invoke(window, [new ImageAnnotation { PageIndex = 0, ImageData = OneDot }, true]);
            menu.Open(window.GetVisualDescendants().OfType<Control>().Prepend(window).First(c => c.ContextMenu == menu));
            Wait(500);
            Assert.True(menu.IsOpen);
            var drawn = menu.GetVisualDescendants().OfType<DrawnIcon>().Where(i => i.IsEffectivelyVisible).ToList();
            Assert.Equal(3, drawn.Count);   // the two flips and Upside Down
            // In the color of the icon each stands for, which is the other tiles' too.
            Assert.All(drawn, icon => Assert.Equal(Assert.IsAssignableFrom<Panel>(icon.GetVisualParent()).Children.OfType<TextBlock>().First(t => t.Name == "Glyph").Foreground, icon.BorderBrush));
            menu.Close();
        }
        finally { window.Close(); }
    });
}
