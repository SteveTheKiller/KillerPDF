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
        int At(int column, int row) => pixels[(row * 160 + column) * 4] switch { 255 => 0, 0 => 1, _ => 100 };
        return ([.. Enumerable.Range(0, 120).Select(r => Enumerable.Range(0, 160).Sum(c => At(c, r))).Where(n => n > 0)],
            [.. Enumerable.Range(0, 160).Select(c => Enumerable.Range(0, 120).Sum(r => At(c, r))).Where(n => n > 0)]);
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
