using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace KillerPDF.Tests;

public sealed class ToolbarSelectedVisualTests
{
    [Fact]
    public void SelectedEditingToolSuppressesToolbarContentShadow()
    {
        string root = FindRepositoryRoot();
        var document = XDocument.Load(Path.Combine(root, "Shell", "MainWindow.xaml"));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";

        XElement toolbarStyle = document.Descendants()
            .Single(element => element.Name.LocalName == "Style" &&
                (string?)element.Attribute(x + "Key") == "ToolbarButton");
        Assert.DoesNotContain(toolbarStyle.Descendants(), element =>
            element.Name.LocalName is "DropShadowEffect" or "BlurEffect" ||
            (element.Name.LocalName == "Setter" && (string?)element.Attribute("Property") == "Effect" &&
                (string?)element.Attribute("Value") != "{x:Null}") ||
            element.Name.LocalName.EndsWith(".Effect", StringComparison.Ordinal));

        string selectionSource = File.ReadAllText(Path.Combine(root, "Shell", "ToolSelection.cs"));
        Assert.Contains("btn.Tag = t == tool ? \"selected\" : null;", selectionSource, StringComparison.Ordinal);
    }

    [Fact]
    public void ToolbarButtonsFillWithTheSelectionWhilePressedAndCarryThe98SeEdge()
    {
        var document = XDocument.Load(Path.Combine(FindRepositoryRoot(), "Shell", "MainWindow.xaml"));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        XElement toolbarStyle = document.Descendants()
            .Single(element => element.Name.LocalName == "Style" &&
                (string?)element.Attribute(x + "Key") == "ToolbarButton");
        XElement[] triggers = [.. toolbarStyle.Descendants().Where(element => element.Name.LocalName == "Trigger")];
        int hover = Array.FindIndex(triggers, t => (string?)t.Attribute("Property") == "IsMouseOver");
        int pressed = Array.FindIndex(triggers, t => (string?)t.Attribute("Property") == "IsPressed");
        Assert.True(pressed > hover && hover >= 0);

        string? Value(XElement trigger, string? target, string property) => (string?)trigger.Elements()
            .Single(s => (string?)s.Attribute("TargetName") == target && (string?)s.Attribute("Property") == property)
            .Attribute("Value");
        Assert.Equal("{DynamicResource SelectionBg}", Value(triggers[pressed], null, "Background"));
        Assert.Equal("{DynamicResource SelectionFg}", Value(triggers[pressed], null, "Foreground"));
        Assert.Equal("{DynamicResource ToolHoverBevelLightThickness}", Value(triggers[hover], "ToolbarBevelLight", "BorderThickness"));
        Assert.Equal("{DynamicResource ToolHoverBevelDarkThickness}", Value(triggers[hover], "ToolbarBevelDark", "BorderThickness"));
        Assert.Equal("{DynamicResource BevelDarkBrush}", Value(triggers[pressed], "ToolbarBevelLight", "BorderBrush"));
        Assert.Equal("{DynamicResource BevelLightBrush}", Value(triggers[pressed], "ToolbarBevelDark", "BorderBrush"));
    }

    // Radios, checks, disclosure arrows and swatches mark their state another way; a fill there
    // would cover the dot, the arrow or the color itself.
    private static readonly string[] NoPressedFill = ["ThemeRadio", "TreeExpander", "OutlineExpander", "CardSwatch", ""];

    [Theory]
    [InlineData("Controls", "Controls.xaml")]
    [InlineData("Shell", "MainWindow.xaml")]
    public void EveryButtonStyleWithAHoverLookAlsoHasAPressedLook(string folder, string file)
    {
        var document = XDocument.Load(Path.Combine(FindRepositoryRoot(), folder, file));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        string[] missing = [.. document.Descendants()
            .Where(element => element.Name.LocalName == "Style" &&
                ((string?)element.Attribute("TargetType") ?? "").EndsWith("Button", StringComparison.Ordinal))
            .Where(style => !NoPressedFill.Contains((string?)style.Attribute(x + "Key") ?? ""))
            .Where(style => Triggers(style, "IsMouseOver") && !Triggers(style, "IsPressed"))
            .Select(style => (string?)style.Attribute(x + "Key") ?? "(implicit)")];

        Assert.Empty(missing);

        static bool Triggers(XElement style, string property) => style.Descendants()
            .Any(element => element.Name.LocalName == "Trigger" && (string?)element.Attribute("Property") == property);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "KillerPDF.csproj")))
                return directory.FullName;
            directory = directory.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate the KillerPDF repository root.");
    }
}
