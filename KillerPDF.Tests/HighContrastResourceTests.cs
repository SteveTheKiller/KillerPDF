using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using KillerFamily.Accessibility;
using KillerPDF.Controls;
using Xunit;

namespace KillerPDF.Tests;

public sealed class HighContrastResourceTests
{
    // A hovered or keyboard-highlighted menu item, and the selected tool-search row, use the
    // system highlight pair in High Contrast; window colors made them look like every other item.
    [Fact]
    public void HighlightedMenuItemsUseTheSystemHighlightColors()
    {
        string source = File.ReadAllText(Path.Combine(
            Path.GetDirectoryName(Path.GetDirectoryName(SourcePath()))!, "Controls", "HighContrastResources.cs"));
        // Refresh takes the system pair as parameters named after SystemColors (highlightBrush for
        // SystemColors.HighlightBrush), so match either spelling.
        string Group(string brush) => string.Concat(Regex.Matches(source,
            @"Brushes\((?:SystemColors\." + brush + "|" + char.ToLowerInvariant(brush[0]) + brush[1..]
            + @"),([^;]*)\);").Select(match => match.Groups[1].Value));

        Assert.Contains("\"MenuHoverBrush\"", Group("HighlightBrush"));
        Assert.Contains("\"MenuHoverTextBrush\"", Group("HighlightTextBrush"));
        Assert.DoesNotContain("\"MenuHoverBrush\"", Group("WindowBrush"));
        Assert.DoesNotContain("\"MenuHoverTextBrush\"", Group("WindowTextBrush"));
    }

    // High Contrast drops every decorative shade, the tab strip's included, and Trash Polka's ink steps aside so each
    // surface shows its system brush.
    [Fact]
    public void HighContrastDropsTheTabShadeAndTheTrashPolkaInk()
    {
        string controls = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(SourcePath()))!, "Controls");
        string overlay = File.ReadAllText(Path.Combine(controls, "HighContrastResources.cs"));
        Match zeroed = Regex.Match(overlay, @"foreach \(string key in new\[\] \{ ""GrainOpacity""(?<keys>[^}]*)\}\) d\[key\] = 0\.0;");
        Assert.True(zeroed.Success);
        Assert.Contains("\"TabStripFadeOpacity\"", zeroed.Groups["keys"].Value);

        string motif = File.ReadAllText(Path.Combine(controls, "ThemeMotif.cs"));
        Assert.Contains("HighContrastResources.GetIsActive(element) || SystemParameters.HighContrast", motif);
        Assert.Contains("HighContrastResources.IsActiveProperty", motif);
    }

    // 98SE gives the live page and its open tab a gray of KillerPDF's own, which the contrast colors don't know. Under a
    // black contrast theme the open tab's name was white on that gray.
    [Fact]
    public void The98SEPageAndOpenTabTakeTheContrastPageColor()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var gray = new SolidColorBrush(Color.FromRgb(0xd4, 0xd4, 0xd4));
                var pane = new Border();
                var window = new Grid { Children = { pane } };
                window.Resources["RetroDocumentFaceBrush"] = gray;
                window.Resources["ContentPaneBrush"] = Brushes.Gray;
                void Contrast(bool on, Brush page)
                {
                    // The kit marks the window first and swaps the colors right after.
                    HighContrastResources.SetIsActive(window, on);
                    RetroContrastFace.Follow(pane);
                    window.Resources["ContentPaneBrush"] = page;
                    pane.Dispatcher.Invoke(() => { }, DispatcherPriority.Render);
                }

                Contrast(true, Brushes.Black);
                Assert.Same(Brushes.Black, pane.TryFindResource("RetroDocumentFaceBrush"));
                Contrast(true, Brushes.White);
                Assert.Same(Brushes.White, pane.TryFindResource("RetroDocumentFaceBrush"));
                Contrast(false, Brushes.Gray);
                Assert.Same(gray, pane.TryFindResource("RetroDocumentFaceBrush"));
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }

    // The name of a chosen radio button or ticked box kept the theme's accent, 1.3:1 on a black contrast theme. The colors
    // have to be handed in before the first one is applied.
    [Fact]
    public void TheNameOfAChosenOptionTakesTheContrastTextColor()
    {
        string app = Path.GetDirectoryName(Path.GetDirectoryName(SourcePath()))!;
        string names = File.ReadAllText(Path.Combine(app, "Controls", "RetroContrastFace.cs"));
        Assert.Contains("HighContrastResources.Add(ContrastColor.WindowText, \"RadioAccentText\")", names);

        string startup = File.ReadAllText(Path.Combine(app, "App.xaml.cs"));
        int handedIn = startup.IndexOf("RetroContrastFace.AddNames();", StringComparison.Ordinal);
        Assert.InRange(handedIn, startup.IndexOf("base.OnStartup(e);", StringComparison.Ordinal),
            startup.IndexOf("AppTheme.Configure();", StringComparison.Ordinal));
    }

    // The lighter gray is also how 98SE shows which split pane has focus. A contrast theme makes both panes one color, so
    // the open tab of the pane with focus takes the line the other themes draw there.
    [Fact]
    public void The98SEPaneWithFocusKeepsAMarkUnderAContrastTheme()
    {
        var viewer = System.Xml.Linq.XDocument.Load(Path.Combine(
            Path.GetDirectoryName(Path.GetDirectoryName(SourcePath()))!, "Controls", "Viewer", "PdfViewer.xaml"));
        var lines = viewer.Descendants().Where(e => e.Name.LocalName is "DataTrigger" or "MultiDataTrigger")
            .Select(trigger => (
                When: trigger.Name.LocalName == "DataTrigger"
                    ? new[] { (string?)trigger.Attribute("Binding") + "=" + (string?)trigger.Attribute("Value") }
                    : trigger.Descendants().Where(e => e.Name.LocalName == "Condition")
                        .Select(c => (string?)c.Attribute("Binding") + "=" + (string?)c.Attribute("Value")).ToArray(),
                Line: trigger.Elements().FirstOrDefault(s => (string?)s.Attribute("TargetName") == "tabAccentLine"
                    && (string?)s.Attribute("Property") == "Visibility")?.Attribute("Value")?.Value))
            .Where(t => t.Line != null).ToArray();

        // The last match wins, so the contrast mark has to come after the trigger that hides the line in 98SE.
        var (when, line) = lines[^1];
        Assert.Equal("Visible", line);
        Assert.Equal(
            new[]
            {
                "{Binding (a11y:HighContrastResources.IsActive), RelativeSource={RelativeSource AncestorType=local:PdfViewer}}=True",
                "{Binding PaneFocused}=True", "{Binding UseRetroTabChrome}=True",
            },
            when.Order(StringComparer.Ordinal));
        Assert.Contains(lines[..^1], t => t.Line == "Collapsed" && t.When.SequenceEqual(new[] { "{Binding UseRetroTabChrome}=True" }));
    }

    private static string SourcePath([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;
}
