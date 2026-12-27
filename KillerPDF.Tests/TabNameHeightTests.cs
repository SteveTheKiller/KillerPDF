using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Xml.Linq;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>
/// In 98SE the open tab's name stands a fixed step above the other tabs' names. The step grows with the app size and no more.
/// At 125% and 150% the names were rounded in opposite directions, which made it a third larger. No window is opened.
/// </summary>
public sealed class TabNameHeightTests
{
    private const string X = "http://schemas.microsoft.com/winfx/2006/xaml", Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

    [Theory]
    [InlineData(1.0, 1.0)]
    [InlineData(1.1, 1.0)]
    [InlineData(1.25, 1.0)]
    [InlineData(1.5, 1.0)]
    [InlineData(2.0, 1.0)]
    [InlineData(1.0, 1.25)]
    [InlineData(1.0, 1.5)]
    [InlineData(1.0, 1.75)]
    [InlineData(1.0, 2.0)]
    public void TheOpenTabsNameKeepsItsStepAtEverySize(double size, double display)
    {
        double step = 0;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { step = Step(size, display) * display; }
            catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "The tabs' names took too long to lay out.");
        if (failure != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        // Display scaling puts every edge on a whole pixel, so there the step may be off by less than one.
        Assert.Equal(3 * size * display, step, display == 1 ? 0.1 : 0.9);
    }

    [Fact]
    public void TheViewerStopsRoundingTheNamesOnlyWhileTheAppIsZoomed()
    {
        string folder = Path.Combine(Root(), "Controls", "Viewer");
        Assert.Contains("Resources[\"TabNameRounding\"] = scale == 1;", File.ReadAllText(Path.Combine(folder, "PdfViewer.TabPlacement.cs")), StringComparison.Ordinal);
        Assert.Contains("Resources[\"TabNameRounding\"] = true;", File.ReadAllText(Path.Combine(folder, "PdfViewer.xaml.cs")), StringComparison.Ordinal);
    }

    private static double Step(double size, double display)
    {
        XDocument viewer = XDocument.Load(Path.Combine(Root(), "Controls", "Viewer", "PdfViewer.xaml"));
        XDocument kit = XDocument.Load(Path.Combine(Root(), "Themes", "98SE.xaml")), own = XDocument.Load(Path.Combine(Root(), "Themes", "App", "98SE.xaml"));
        Border closed = Face(viewer, Sides(own, "RetroTabInactiveMargin"), Sides(own, "RetroTabInactivePadding"));
        Border open = Face(viewer, Sides(kit, "TabActiveMargin"), Sides(kit, "TabActivePadding"));
        // 98SE's tabs round their names only while the app size is 100% (PdfViewer.SetAppScale).
        bool rounds = !viewer.Descendants().Any(item => item.Name.LocalName == "Setter" && (string?)item.Attribute("TargetName") == "tabContents"
            && (string?)item.Attribute("Property") == "UseLayoutRounding" && (string?)item.Attribute("Value") == "{DynamicResource TabNameRounding}") || size == 1;
        foreach (Border tab in new[] { closed, open }) Assert.IsType<DockPanel>(tab.FindName("tabContents")).UseLayoutRounding = rounds;
        var strip = new UniformGrid { Columns = 2 };
        strip.Children.Add(closed);
        strip.Children.Add(open);
        double bandHeight = double.Parse(Value(kit, "TabBandHeight"), CultureInfo.InvariantCulture);
        var band = new Border { Height = bandHeight, Width = 340, Child = strip, UseLayoutRounding = true, LayoutTransform = new ScaleTransform(size, size) };
        band.Resources["TabTitleFontSize"] = 11.0;
        band.Resources["TabCloseFontSize"] = 14.0;
        band.Resources["TabCloseMargin"] = Sides(kit, "TabCloseMargin");
        band.Resources["TabLabelInset"] = new Thickness(0);
        band.Resources["MonoFont"] = band.Resources["UiFont"] = new FontFamily("Microsoft Sans Serif");
        band.Resources["TabPlacementTransform"] = Transform.Identity;
        TextOptions.SetTextFormattingMode(band, size == 1 ? TextFormattingMode.Display : TextFormattingMode.Ideal);
        var host = new Grid { UseLayoutRounding = true };
        host.Children.Add(band);
        VisualTreeHelper.SetRootDpi(host, new DpiScale(display, display));
        host.Measure(new Size(800, 100));
        host.Arrange(new Rect(0, 0, 800, 100));
        host.UpdateLayout();
        return Baseline(closed) - Baseline(open);

        double Baseline(Border tab)
        {
            TextBlock name = Assert.IsType<TextBlock>(tab.FindName("tabLbl"));
            return name.TranslatePoint(new Point(0, name.BaselineOffset), host).Y;
        }
    }

    // The tab as PdfViewer.xaml writes it, without the parts that need the app's own assembly. None of them takes part in the name's place.
    private static Border Face(XDocument viewer, Thickness margin, Thickness padding)
    {
        XName named = XName.Get("Name", X);
        var markup = new XElement(viewer.Descendants().Single(item => (string?)item.Attribute(named) == "tabBd"));
        foreach (XElement item in markup.Descendants().Where(item => (string?)item.Attribute(named) == "tabMark" || item.Name.LocalName == "RetroTabLines").ToList())
            item.Remove();
        string[] app = ["MouseDown", "MouseRightButtonUp", "PreviewMouseLeftButtonDown", "PreviewMouseMove", "PreviewMouseLeftButtonUp", "Click",
            "RetroBottomEdges", "DividerBrush", "FootEdge", "FootShade"];
        foreach (XAttribute item in markup.DescendantsAndSelf().Attributes()
                     .Where(item => app.Contains(item.Name.LocalName) || item.Name.NamespaceName.StartsWith("clr-namespace:KillerPDF", StringComparison.Ordinal)).ToList())
            item.Remove();
        markup.Name = XName.Get("Border", Presentation);
        var context = new ParserContext();
        context.XmlnsDictionary.Add("", Presentation);
        context.XmlnsDictionary.Add("x", X);
        var face = (Border)XamlReader.Parse(markup.ToString(), context);
        face.DataContext = new { TabLabel = "Example.pdf", TabTip = "Example.pdf" };
        face.Margin = margin;
        face.Padding = padding;
        return face;
    }

    private static string Value(XDocument theme, string key) => theme.Root!.Elements().Single(item => (string?)item.Attribute(XName.Get("Key", X)) == key).Value;

    private static Thickness Sides(XDocument theme, string key) => Sides(Value(theme, key));

    private static Thickness Sides(string text)
    {
        double[] sides = [.. text.Split(',').Select(side => double.Parse(side, CultureInfo.InvariantCulture))];
        return new Thickness(sides[0], sides[1], sides[2], sides[3]);
    }

    private static string Root()
    {
        string? folder = AppContext.BaseDirectory;
        while (folder != null && !File.Exists(Path.Combine(folder, "KillerPDF.csproj"))) folder = Path.GetDirectoryName(folder);
        return Assert.IsType<string>(folder);
    }
}
