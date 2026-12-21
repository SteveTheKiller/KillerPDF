using System.IO;
using System.Xml.Linq;
using Xunit;

namespace KillerPDF.Tests;

public sealed class KeyboardFocusRingStyleTests
{
    // A style that sets FocusVisualStyle to null switches the family keyboard ring off for every
    // control that uses it (the toolbar buttons, the rail, the folder tree, check rows and the danger
    // close button) once the style is applied again, as it is on a theme change. WPF only draws
    // FocusVisualStyle for keyboard focus, so leaving it to the family ring keeps clicks ring-free.
    [Fact]
    public void NoSharedStyleSwitchesTheKeyboardFocusRingOff()
    {
        var xaml = XDocument.Load(Path.Combine(RepositoryRoot(), "Controls", "Controls.xaml"));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var off = xaml.Descendants()
            .Where(e => e.Name.LocalName == "Setter" && (string?)e.Attribute("Property") == "FocusVisualStyle"
                && (string?)e.Attribute("Value") == "{x:Null}")
            .Select(e => (string?)e.Parent?.Attribute(x + "Key") ?? "(implicit)")
            .ToList();
        Assert.Empty(off);
    }

    // ThemeCheck rows are only as tall as their 16px box, so the automatic ring would be the compact one
    // drawn around the layout bounds, starting on the box and running past the hover fill. The style
    // carries its own ring on the fill's edge instead, for the theme flyout, App Settings and every other row.
    [Fact]
    public void ThemeCheckFocusRingTracesItsHoverFill()
    {
        var xaml = XDocument.Load(Path.Combine(RepositoryRoot(), "Controls", "Controls.xaml"));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        XElement style = xaml.Descendants().Single(e => e.Name.LocalName == "Style" && (string?)e.Attribute(x + "Key") == "ThemeCheck");
        string? fill = style.Descendants().Single(e => e.Name.LocalName == "Border" && (string?)e.Attribute(x + "Name") == "bd")
            .Attribute("Margin")?.Value;
        XElement focus = style.Elements().Single(e => e.Name.LocalName == "Setter" && (string?)e.Attribute("Property") == "FocusVisualStyle");
        XElement ring = focus.Descendants().Single(e => e.Name.LocalName == "FocusRing");
        Assert.Equal("clr-namespace:KillerFamily.Accessibility", ring.Name.NamespaceName);
        Assert.Equal("-8,0,2,0", fill);
        Assert.Equal(fill, ring.Attribute("Margin")?.Value);
    }

    // The page area's own PreviewMouseDown handler marks presses handled (pan, marquee, crop) before
    // the ring hears them, so a click on the page left the keyboard ring on screen. The ring listens
    // with handledEventsToo, so any press on its control hides it, whoever handles that press.
    [Fact]
    public void APressHidesTheRingEvenWhenTheControlHandlesIt()
    {
        string source = File.ReadAllText(Path.Combine(RepositoryRoot(), "Controls", "AccessibleControls.cs"));
        Assert.DoesNotContain("PreviewMouseDown += HideOnPress", source, StringComparison.Ordinal);
        foreach (string routed in new[] { "PreviewMouseDownEvent", "PreviewStylusDownEvent", "PreviewTouchDownEvent" })
            Assert.Contains($"_pressed.AddHandler(UIElement.{routed}, HidePress, handledEventsToo: true);", source, StringComparison.Ordinal);
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "KillerPDF.csproj"))) return directory.FullName;
            directory = directory.Parent;
        }
        throw new InvalidOperationException("KillerPDF.csproj was not found above the test output.");
    }
}
