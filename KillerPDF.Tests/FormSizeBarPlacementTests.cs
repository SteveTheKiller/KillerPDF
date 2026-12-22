using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Xunit;

namespace KillerPDF.Tests;

// The font bar under a focused form field, placed by the built app's own viewer. It is laid out off-screen
// with no window, as ClassicDisabledButtonTests does.
public sealed class FormSizeBarPlacementTests
{
    // In a narrow window the bar used to stay under the field and lose the buttons past the pane's edge.
    [Theory]
    [InlineData(20)]
    [InlineData(300)]
    [InlineData(560)]
    public void TheWholeBarStaysInsideThePane(double fieldX) => OnSta(() =>
    {
        var pane = new Pane(700, 600);
        Border bar = pane.ShowBarUnder(fieldX, 100);

        Rect color = pane.BoundsOf(LastControl(bar));
        Assert.True(color.Width >= 16 && color.Right <= pane.Width, $"The color button ends at {color.Right} in a pane {pane.Width} wide.");
        Assert.True(pane.BoundsOf(bar).Left >= 0);
    });

    [Fact]
    public void ABarWithRoomStartsAtTheFieldsLeftEdge() => OnSta(() =>
    {
        var pane = new Pane(900, 600);
        Border bar = pane.ShowBarUnder(120, 100);
        Assert.Equal(120, pane.BoundsOf(bar).Left, 1);
        Assert.Equal(100 + Pane.FieldHeight + 4, pane.BoundsOf(bar).Top, 1);
    });

    // Arabic, Hebrew, Persian and Urdu mirror everything round the pages, so there the bar starts at the
    // field's right edge. It used to end at the field's left edge, beside the field.
    [Fact]
    public void InARightToLeftLanguageTheBarStartsAtTheFieldsRightEdge() => OnSta(() =>
    {
        var pane = new Pane(900, 600, FlowDirection.RightToLeft);
        Border bar = pane.ShowBarUnder(120, 100);
        Assert.Equal(120, pane.BoundsOf(bar).Left, 1);   // measured from the right, as the field's place is
    });

    // Nothing can make it fit, so it keeps its first controls and gives up its last ones.
    [Fact]
    public void ABarWiderThanThePaneStartsAtItsLeftEdge() => OnSta(() =>
    {
        var pane = new Pane(260, 600);
        Border bar = pane.ShowBarUnder(90, 100);
        Assert.Equal(0, pane.BoundsOf(bar).Left, 1);
    });

    [Fact]
    public void ABarUnderTheLowestFieldGoesAboveItWhole() => OnSta(() =>
    {
        var pane = new Pane(700, 600);
        double fieldY = pane.Height - Pane.FieldHeight - 6;
        Border bar = pane.ShowBarUnder(560, fieldY);
        Rect at = pane.BoundsOf(bar);
        Assert.Equal(fieldY - 4, at.Bottom, 1);
        Assert.True(at.Top >= 0);
        Assert.True(pane.BoundsOf(LastControl(bar)).Right <= pane.Width);
    });

    // The bar is open while the window is dragged narrower, then wider again.
    [Fact]
    public void AnOpenBarFollowsThePanesWidth() => OnSta(() =>
    {
        var pane = new Pane(900, 600);
        Border bar = pane.ShowBarUnder(400, 100);
        pane.Resize(620, 600);
        Assert.True(pane.BoundsOf(LastControl(bar)).Right <= pane.Width);
        pane.Resize(900, 600);
        Assert.Equal(400, pane.BoundsOf(bar).Left, 1);
    });

    private static FrameworkElement LastControl(Border bar) =>
        (FrameworkElement)((StackPanel)bar.Child).Children[^1];

    // The real viewer, whose window answers only for its text.
    private sealed class Pane
    {
        internal const double FieldHeight = 24;
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private readonly FrameworkElement _viewer;
        private readonly Grid _area;

        internal Pane(double width, double height, FlowDirection direction = FlowDirection.LeftToRight)
        {
            string config = AppContext.BaseDirectory.Contains("Release", StringComparison.OrdinalIgnoreCase) ? "Release" : "Debug";
            var root = new DirectoryInfo(AppContext.BaseDirectory);
            while (root is not null && !File.Exists(Path.Combine(root.FullName, "KillerPDF.csproj"))) root = root.Parent;
            Assembly app = Assembly.LoadFrom(Path.Combine(root!.FullName, "bin", config, "net10.0-windows", "KillerPDF.dll"));
            Type type = app.GetType("KillerPDF.Controls.PdfViewer", throwOnError: true)!;
            _viewer = (FrameworkElement)Activator.CreateInstance(type)!;
            _viewer.FlowDirection = direction;
            PropertyInfo host = type.GetProperty("Host", Any)!;
            host.SetValue(_viewer, DispatchProxy.Create(host.PropertyType, typeof(TextOnlyHost)));
            var pages = (ScrollViewer)type.GetField("PagePreviewPanel", Any)!.GetValue(_viewer)!;
            pages.Visibility = Visibility.Visible;
            _area = (Grid)pages.Parent;
            Resize(width, height);
        }

        internal double Width => _area.ActualWidth;
        internal double Height => _area.ActualHeight;

        internal void Resize(double width, double height)
        {
            _viewer.Measure(new Size(width, height));
            _viewer.Arrange(new Rect(0, 0, width, height));
            _viewer.UpdateLayout();
        }

        internal Border ShowBarUnder(double x, double y)
        {
            var field = new TextBox
            {
                Width = 120, Height = FieldHeight, Margin = new Thickness(x, y, 0, 0), FlowDirection = FlowDirection.LeftToRight,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top
            };
            _area.Children.Add(field);
            _viewer.UpdateLayout();
            _viewer.GetType().GetMethod("ShowFormSizeBar", Any)!.Invoke(_viewer, [field, "Name", 1.0]);
            _viewer.UpdateLayout();
            return (Border)_viewer.GetType().GetField("_formSizeBar", Any)!.GetValue(_viewer)!;
        }

        internal Rect BoundsOf(FrameworkElement element) =>
            element.TransformToAncestor(_area).TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));
    }

    public class TextOnlyHost : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            Type result = method!.ReturnType;
            if (method.Name == "Loc") return "Font size:";
            return result.IsValueType && result != typeof(void) ? Activator.CreateInstance(result) : null;
        }
    }

    private static void OnSta(Action body)
    {
        Exception? error = null;
        var thread = new Thread(() => { try { body(); } catch (Exception e) { error = e; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }
}
