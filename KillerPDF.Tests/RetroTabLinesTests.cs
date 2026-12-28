using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerPDF.Controls;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>A 98SE tab's edges are one sharp line each, side by side, at every app size and wherever the tab lands. Drawn in
/// a source that is never shown.</summary>
public sealed class RetroTabLinesTests
{
    private static readonly Color Gray = Color.FromRgb(0x80, 0x80, 0x80), Face = Color.FromRgb(0xd4, 0xd4, 0xd4), Strip = Color.FromRgb(0xc0, 0xc0, 0xc0);

    [Theory]
    [InlineData(1.0, 1)]
    [InlineData(1.1, 1)]
    [InlineData(1.25, 1)]
    [InlineData(1.4, 1)]
    [InlineData(1.5, 1)]
    [InlineData(2.5, 2)]
    public void EveryLineIsWholeAndNextToItsNeighbor(double scale, int thick) => OnSta(() =>
    {
        // At 100% everything stands on whole pixels already.
        for (double at = 0; at < (scale == 1 ? 0.1 : 1); at += 0.15)
        {
            var (picture, wide) = Draw(scale, at);
            // Down the middle: strip, the gray outline, the white line, the face, then the gray and white lines at the foot.
            Check(Runs(y => picture[y * wide + (int)(60 * scale)], picture.Length / wide), $"rows at {scale} and {at}");
            // Across: the tab's left side.
            Check(Runs(x => picture[(int)(25 * scale) * wide + x], (int)(60 * scale)), $"columns at {scale} and {at}");
        }

        void Check(List<(Color Color, int Long)> runs, string where)
        {
            string all = $"{where}: " + string.Join(" ", runs.Select(r => $"{r.Color}x{r.Long}"));
            Assert.True(runs.Count >= 4 && runs[0].Color == Strip && runs[1] == (Gray, thick) && runs[2] == (Colors.White, thick) && runs[3].Color == Face, all);
            if (runs.Count > 4) Assert.True(runs.Count >= 6 && runs[4] == (Gray, thick) && runs[5].Color == Colors.White, all);
        }
    });

    // The strip snaps what it holds to pixels (SnapsToDevicePixels). Done again to lines that already stand on whole pixels,
    // that pushed the white line under the closed tabs up into the gray one.
    [Theory]
    [InlineData(0.98)]
    [InlineData(1.04)]
    [InlineData(1.1)]
    [InlineData(1.6)]
    [InlineData(1.8)]
    public void TheWhiteLineUnderTheClosedTabsIsWholeInAStripThatSnaps(double scale) => OnSta(() =>
    {
        for (double at = 0; at < 1; at += 0.15)
        {
            var (picture, wide) = Draw(scale, at, snaps: true);
            var runs = Runs(y => picture[y * wide + (int)(140 * scale)], picture.Length / wide);
            Assert.True(runs.Count >= 3 && runs[0].Item1 == Strip && runs[1] == (Gray, 1) && runs[2] == (Colors.White, 1), $"{scale} and {at}: " + string.Join(" ", runs.Select(r => $"{r.Item1}x{r.Item2}")));
        }
    });

    // The band's own height is no whole number of pixels here, so WPF gives it less than it asked for and cuts it there.
    [Theory]
    [InlineData(1.04)]
    [InlineData(1.8)]
    public void TheTabBandDoesNotCutTheLineUnderIt(double scale) => OnSta(() =>
    {
        var band = new TabStripBand { Height = 28, VerticalAlignment = VerticalAlignment.Top, LayoutTransform = new ScaleTransform(scale, scale), Child = new Grid() };
        var root = new Grid { UseLayoutRounding = true, Children = { band }, RowDefinitions = { new RowDefinition { Height = new GridLength(Math.Floor(28 * scale)) }, new RowDefinition() } };
        root.Measure(new Size(300, 100));
        root.Arrange(new Rect(0, 0, 300, 100));
        Geometry? cut = System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(band);
        Assert.True(cut == null || cut.Bounds.Bottom >= 30, $"cut at {cut?.Bounds}");
    });

    // The page draws its two edge lines where they fall, between two pixels at an uneven app size. The open tab leaves nothing of them under itself.
    [Theory]
    [InlineData(0.98)]
    [InlineData(1.1)]
    [InlineData(1.24)]
    [InlineData(1.4)]
    public void TheOpenTabAndThePageAreOneSurface(double scale) => OnSta(() =>
    {
        for (double at = 0; at < 1; at += 0.15)
        {
            var (picture, wide) = Draw(scale, at, open: true);
            var runs = Runs(y => picture[y * wide + (int)(60 * scale)], (int)(60 * scale));
            Assert.True(runs.Count == 4 && runs[3].Item1 == Face, $"{scale} and {at}: " + string.Join(" ", runs.Select(r => $"{r.Item1}x{r.Item2}")));
        }
    });

    // The strip ends inside a pixel at an uneven app size, so a gray line that ran on under the open tab showed there.
    [Theory]
    [InlineData(0.98)]
    [InlineData(1.24)]
    public void TheLineAtTheTabsFootStopsAtTheOpenTab(double scale) => OnSta(() =>
    {
        for (double at = 0; at < 1; at += 0.15)
        {
            var (picture, wide) = Draw(scale, at, breaks: true);
            bool GrayAt(int x) => Enumerable.Range((int)(37 * scale), (int)(6 * scale)).Any(y => picture[y * wide + (int)(x * scale)] == Gray);
            Assert.Equal((true, false, false, true), (GrayAt(15), GrayAt(23), GrayAt(115), GrayAt(140)));
        }
    });

    // A tab that was just closed is no longer in the window. The line then runs all the way.
    [Fact]
    public void TheLineRunsOnWhenItsTabIsGone() => OnSta(() =>
    {
        var (picture, wide) = Draw(1.24, 0, breaks: true, gone: true);
        Assert.All(new[] { 15, 23, 60, 115, 140 }, x => Assert.Contains(Enumerable.Range(45, 8), y => picture[y * wide + (int)(x * 1.24)] == Gray));
    });

    private static List<(Color, int)> Runs(Func<int, Color> at, int count)
    {
        var runs = new List<(Color Color, int Long)>();
        for (int i = 0; i < count; i++)
            if (runs.Count > 0 && runs[^1].Color == at(i)) runs[^1] = (at(i), runs[^1].Long + 1);
            else runs.Add((at(i), 1));
        return runs;
    }

    private static (Color[] Picture, int Wide) Draw(double scale, double at, bool open = false, bool breaks = false, bool gone = false, bool snaps = false)
    {
        var card = new Border { Margin = new Thickness(10, 39, 10, 0), Height = 30 };
        if (open)
        {
            (card.BorderBrush, card.BorderThickness, card.Background) = (new SolidColorBrush(Gray), new Thickness(0, 1, 0, 0), new SolidColorBrush(Face));
            card.Child = new Border { BorderBrush = Brushes.White, BorderThickness = new Thickness(0, 1, 0, 0) };
        }
        var lines = new Grid();
        lines.Children.Add(new RetroTabLines { BorderThickness = new Thickness(1, 1, 1, 0), BorderBrush = new SolidColorBrush(Gray) });
        lines.Children.Add(new RetroTabLines { Margin = new Thickness(1, 1, 0, 0), BorderThickness = new Thickness(1, 1, 0, 0), BorderBrush = Brushes.White });
        // An inactive tab ends on the card's edge, where the gray line begins. The open one runs on over the card's two lines.
        var tab = new RetroTabBorder { Margin = new Thickness(20, 10, 40, 0), Height = open ? 31 : 29, VerticalAlignment = VerticalAlignment.Top, Background = new SolidColorBrush(Face), Child = lines, FootEdge = card, JoinsPage = open };
        var gray = new RetroTabLines { Height = 1, Margin = new Thickness(10, 39, 10, 0), VerticalAlignment = VerticalAlignment.Top, Background = new SolidColorBrush(Gray) };
        var white = new RetroTabLines { Height = 1, Margin = new Thickness(10, 40, 10, 0), VerticalAlignment = VerticalAlignment.Top, Background = Brushes.White };
        gray.Follow(tab, card);
        white.Follow(tab, card);
        if (breaks) (gray.BreaksAtTab, tab.Opacity) = (true, 0);   // what lies under the tab
        if (gone)
        {
            var closed = new RetroTabBorder { Width = 100, Height = 29 };
            closed.Measure(new Size(200, 200));
            closed.Arrange(new Rect(0, 0, 100, 29));
            gray.Follow(closed, card);
        }
        if (open) gray.Visibility = white.Visibility = Visibility.Collapsed;
        var inside = new Grid { Width = 160, Height = open ? 69 : 41, Margin = new Thickness(at / scale, at / scale, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Children = { card, gray, white, tab } };
        inside.SnapsToDevicePixels = snaps;
        inside.Resources["RetroTabJoinVisibility"] = Visibility.Visible;
        var root = new Border { Background = new SolidColorBrush(Strip), Child = new Grid { LayoutTransform = new ScaleTransform(scale, scale), Children = { inside } } };
        var parameters = new HwndSourceParameters("RetroTabLines", 300, 80) { ParentWindow = new IntPtr(-3), WindowStyle = 0 };   // a message window, which is never on screen
        using var source = new HwndSource(parameters) { RootVisual = root };
        double dpi = source.CompositionTarget.TransformToDevice.M11;
        int wide = (int)(170 * scale), high = (int)((open ? 69 : 41) * scale + at) + 4;
        root.Measure(new Size(wide / dpi, high / dpi));
        root.Arrange(new Rect(0, 0, wide / dpi, high / dpi));
        root.UpdateLayout();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        var bitmap = new RenderTargetBitmap(wide, high, 96 * dpi, 96 * dpi, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var bytes = new byte[wide * high * 4];
        bitmap.CopyPixels(bytes, wide * 4, 0);
        return ([.. Enumerable.Range(0, wide * high).Select(i => Color.FromRgb(bytes[i * 4 + 2], bytes[i * 4 + 1], bytes[i * 4]))], wide);
    }

    private static void OnSta(Action test)
    {
        Exception? failure = null;
        var thread = new Thread(() => { try { test(); } catch (Exception ex) { failure = ex; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "The STA test timed out.");
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
