using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerPDF.Controls;
using Xunit;

namespace KillerPDF.Tests;

// The new tab button's plus, laid out and drawn off-screen under the app size's zoom. No window is created.
public sealed class CrispPlusTests
{
    // At 125% a window 4 pixels narrower was enough to make the plus twice as thick.
    [Theory]
    [InlineData(1.0, 11, 1)]
    [InlineData(1.1, 12, 1)]
    [InlineData(1.25, 14, 1)]
    [InlineData(1.5, 16, 2)]
    [InlineData(2.0, 22, 2)]
    public void ThePlusIsAsThickInAWindowOfAnySize(double appSize, int length, int thick) => OnSta(() =>
    {
        foreach (FlowDirection direction in Enum.GetValues<FlowDirection>())
            for (int at = 0; at < 20; at++)
            {
                (int[] rows, int[] columns) = Ink(new CrispPlus { Width = 11, Height = 11, Fill = Brushes.Black }, appSize, 30 + at * 0.8, 20 + at * 0.35, direction);
                string where = $"{direction}, {at}: rows {string.Join(" ", rows)}, columns {string.Join(" ", columns)}";
                Assert.True(rows.Length == length && columns.Length == length, where);
                Assert.True(rows.Count(n => n == length) == thick && columns.Count(n => n == length) == thick, where);
                Assert.True(rows.Count(n => n == thick) == length - thick && columns.Count(n => n == thick) == length - thick, where);
            }
    });

    // 98SE's X: two strokes, two pixels wide in every row, that meet in the middle one. It was blurred at 125% and 150%.
    [Theory]
    [InlineData(1.0, 10, 9, 1)]
    [InlineData(1.1, 10, 9, 1)]
    [InlineData(1.25, 12, 11, 1)]
    [InlineData(1.5, 14, 13, 1)]
    [InlineData(2.0, 20, 18, 2)]
    public void TheCloseMarkIsSharpWhereverItStands(double scale, int wide, int high, int line) => OnSta(() =>
    {
        foreach (FlowDirection direction in Enum.GetValues<FlowDirection>())
            for (int at = 0; at < 20; at++)
            {
                (int[] rows, int[] columns) = Ink(new CaptionMark { Width = 10, Height = 9, Fill = Brushes.Black }, scale, 30 + at * 0.8, 20 + at * 0.35, direction);
                string where = $"{direction}, {at}: rows {string.Join(" ", rows)}, columns {string.Join(" ", columns)}";
                Assert.True(rows.Length == high && columns.Length == wide, where);
                Assert.True(rows.Select((n, row) => n == (row / line == high / line / 2 ? 2 : 4) * line).All(right => right), where);
            }
    });

    // The maximize box: a bar as thick as the minimize mark, and one sharp line on the other three sides.
    [Theory]
    [InlineData(1.0, 11, 10, 2, 1)]
    [InlineData(1.1, 12, 11, 2, 1)]
    [InlineData(1.25, 14, 13, 3, 1)]
    [InlineData(1.5, 17, 15, 3, 1)]
    [InlineData(2.0, 22, 20, 4, 2)]
    public void TheMaximizeMarkIsSharpWhereverItStands(double scale, int wide, int high, int bar, int line) => OnSta(() =>
    {
        foreach (FlowDirection direction in Enum.GetValues<FlowDirection>())
            for (int at = 0; at < 20; at++)
            {
                (int[] rows, int[] columns) = Ink(new CaptionMark { IsBox = true, Width = 11, Height = 10, Fill = Brushes.Black }, scale, 30 + at * 0.8, 20 + at * 0.35, direction);
                string where = $"{direction}, {at}: rows {string.Join(" ", rows)}, columns {string.Join(" ", columns)}";
                Assert.True(rows.Length == high && columns.Length == wide, where);
                Assert.True(rows.Select((n, row) => n == (row < bar || row >= high - line ? wide : 2 * line)).All(right => right), where);
            }
    });

    // What the buttons had before, as shapes in their own units. At a whole scale that was right already.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void At100PercentTheMarksAreAsTheyWere(bool box) => OnSta(() =>
    {
        FrameworkElement before = box
            ? new Grid { Width = 11, Height = 10, SnapsToDevicePixels = true, Children = {
                new System.Windows.Shapes.Rectangle { Stroke = Brushes.Black, StrokeThickness = 1, Fill = Brushes.Transparent },
                new System.Windows.Shapes.Rectangle { Height = 2, Fill = Brushes.Black, VerticalAlignment = VerticalAlignment.Top } } }
            : new System.Windows.Shapes.Path { Width = 10, Height = 9, Fill = Brushes.Black, SnapsToDevicePixels = true, Data = Geometry.Parse(
                "M0,0h2v1h-2z M8,0h2v1h-2z M1,1h2v1h-2z M7,1h2v1h-2z M2,2h2v1h-2z M6,2h2v1h-2z M3,3h4v1h-4z M4,4h2v1h-2z M3,5h4v1h-4z M2,6h2v1h-2z M6,6h2v1h-2z M1,7h2v1h-2z M7,7h2v1h-2z M0,8h2v1h-2z M8,8h2v1h-2z") };
        RenderOptions.SetEdgeMode(before, EdgeMode.Aliased);
        FrameworkElement now = box ? new CaptionMark { IsBox = true, Width = 11, Height = 10, Fill = Brushes.Black } : new CaptionMark { Width = 10, Height = 9, Fill = Brushes.Black };

        Assert.Equal(Pixels(before, 1, 30, 20, FlowDirection.LeftToRight), Pixels(now, 1, 30, 20, FlowDirection.LeftToRight));
    });

    /// <summary>SOURCE PIN: the window's buttons and the cards' X draw them, and the blurred path is gone.</summary>
    [Fact]
    public void TheWindowsButtonsHaveThoseMarks()
    {
        static string Here([CallerFilePath] string file = "") => file;
        string window = File.ReadAllText(Path.Combine(Path.GetDirectoryName(Here())!, "..", "Shell", "MainWindow.xaml"));
        Assert.Equal(1, window.Split("<ctrl:CaptionMark ").Length - 1);          // the cards' X
        Assert.Equal(2, window.Split("<ctrl:RetroCaptionFace ").Length - 1);     // the window's buttons, with the kit's marks
        Assert.DoesNotContain("M0,0h2v1h-2z", window);
    }

    /// <summary>SOURCE PIN: the button is in the document pane, which can't be made without its window.</summary>
    [Fact]
    public void TheNewTabButtonHasThatPlus()
    {
        static string Here([CallerFilePath] string file = "") => file;
        string pane = File.ReadAllText(Path.Combine(Path.GetDirectoryName(Here())!, "..", "Controls", "Viewer", "PdfViewer.xaml"));
        int button = pane.IndexOf("x:Name=\"NewTabBtn\"", StringComparison.Ordinal);
        Assert.Contains("<local:CrispPlus ", pane[button..pane.IndexOf("</Button>", button, StringComparison.Ordinal)]);
    }

    /// <summary>How many black pixels each row and each column of the plus has. A gray one counts as a hundred, so it fails.</summary>
    private static (int[] Rows, int[] Columns) Ink(FrameworkElement plus, double appSize, double x, double y, FlowDirection direction)
    {
        byte[] pixels = Pixels(plus, appSize, x, y, direction);
        int At(int column, int row) => pixels[(row * 160 + column) * 4] switch { 255 => 0, 0 => 1, _ => 100 };
        return ([.. Enumerable.Range(0, 120).Select(r => Enumerable.Range(0, 160).Sum(c => At(c, r))).Where(n => n > 0)],
            [.. Enumerable.Range(0, 160).Select(c => Enumerable.Range(0, 120).Sum(r => At(c, r))).Where(n => n > 0)]);
    }

    private static byte[] Pixels(FrameworkElement plus, double appSize, double x, double y, FlowDirection direction)
    {
        plus.HorizontalAlignment = HorizontalAlignment.Left;
        plus.VerticalAlignment = VerticalAlignment.Top;
        plus.Margin = new Thickness(x, y, 0, 0);
        var zoomed = new Grid { LayoutTransform = new ScaleTransform(appSize, appSize), FlowDirection = direction, Children = { plus } };
        var host = new Border { Background = Brushes.White, Child = zoomed };
        host.Measure(new Size(160, 120));
        host.Arrange(new Rect(0, 0, 160, 120));
        plus.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));   // as in a window
        plus.InvalidateArrange();
        host.UpdateLayout();
        var picture = new RenderTargetBitmap(160, 120, 96, 96, PixelFormats.Pbgra32);
        picture.Render(host);
        var pixels = new byte[160 * 120 * 4];
        picture.CopyPixels(pixels, 160 * 4, 0);
        return pixels;
    }

    private static void OnSta(Action test)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { test(); }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "The STA test timed out.");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
