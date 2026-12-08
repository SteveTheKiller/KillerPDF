using System.Globalization;
using System.Windows;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

// The interface reads right to left for a language written that way (Arabic, Hebrew, and any later one
// Windows marks right to left), and left to right for the rest. The page area never mirrors: a document
// lays out the way it was written, whatever language the buttons are in.
public sealed class LayoutDirectionTests
{
    [Theory]
    [InlineData("ar", true)]
    [InlineData("he-IL", true)]
    [InlineData("fa-IR", true)]
    [InlineData("ur-PK", true)]
    [InlineData("en-US", false)]
    [InlineData("de-DE", false)]
    [InlineData("ja-JP", false)]
    [InlineData("bn-BD", false)]
    [InlineData("hi-IN", false)]
    [InlineData("id-ID", false)]
    public void DirectionFollowsTheLanguage(string culture, bool rightToLeft)
    {
        Assert.Equal(rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            LayoutDirection.For(new CultureInfo(culture)));
    }

    [Fact]
    public void EveryWindowAndPopupTakesTheLanguagesDirection()
    {
        string app = ShellSource.Read("App.xaml.cs");
        // Windows on load, and menus and tooltips, which are top-level windows of their own and do not
        // inherit it, each time they open.
        Assert.Contains("LayoutDirection.Install();", app);
        string direction = ShellSource.Read("Services", "LayoutDirection.Wiring.cs");
        Assert.Contains("typeof(Window), FrameworkElement.LoadedEvent", direction);
        Assert.Contains("typeof(ContextMenu), ContextMenu.OpenedEvent", direction);
        Assert.Contains("typeof(ToolTip), ToolTip.OpenedEvent", direction);
        // A language switch turns the windows already open.
        Assert.Contains("LocaleManager.LocaleChanged += ApplyToOpenWindows;", direction);
    }

    [Fact]
    public void ThePageAreaStaysLeftToRight()
    {
        // Page tiles, overlays, search hits and the marquee all share this scroll viewer's coordinates;
        // mirrored, the overlays landed on the wrong side of the line while the page bitmap did not.
        string viewer = ShellSource.Read("Controls", "Viewer", "PdfViewer.xaml");
        string panel = ShellSource.Between(viewer, "<ScrollViewer x:Name=\"PagePreviewPanel\"", ">");
        Assert.Contains("FlowDirection=\"LeftToRight\"", panel);
    }

    [Fact]
    public void StampAndPrintPreviewsStayLeftToRight()
    {
        // Their stamps and N-up pages sit at Canvas.Left offsets; under an inherited right-to-left
        // direction those measure from the right, so the preview showed a left stamp on the right and
        // N-up columns in reverse, unlike the saved or printed page.
        string stamp = ShellSource.Read("Controls", "StampWindow.cs");
        Assert.Contains("var imageHost = new Grid { FlowDirection = FlowDirection.LeftToRight };", stamp);
        string print = ShellSource.Read("Controls", "PrintPreviewWindow.cs");
        string sheet = ShellSource.Between(print, "var sheet = new Grid", "};");
        Assert.Contains("FlowDirection = FlowDirection.LeftToRight", sheet);
    }

    [Fact]
    public void TextInOneLanguageKeepsItsOwnReadingOrder()
    {
        // In a right-to-left window, "Português (Brasil)" read "(Português (Brasil" and the © of the
        // English copyright line jumped to its end. Each language name reads in its own language's direction.
        string menu = ShellSource.Read("Controls", "LanguageMenu.cs");
        Assert.Contains("nameBlock.FlowDirection = LayoutDirection.For(new System.Globalization.CultureInfo(code));", menu);
        string window = ShellSource.Read("Shell", "MainWindow.xaml.cs");
        Assert.Contains("FooterVersionCell.Copyright.FlowDirection = FlowDirection.LeftToRight;", window);
    }
}
