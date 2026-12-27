using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerPDF.Controls;
using Xunit;

namespace KillerPDF.Tests;

// The document tab's face (Controls/RetroTabBorder.cs) and the card's corners at the tab band
// (Controls/CardCorners.cs), laid out and rendered off-screen. No window is created.
public sealed class RetroTabBorderTests
{
    [Fact]
    public void ActiveTabClipsItsContentToTheFaceOnePixelInsideTheOutline() => OnSta(() =>
    {
        var content = new Grid();
        Tab(new CornerRadius(3, 3, 0, 0), new Thickness(0, 3, 0, 0), content);

        Geometry clip = Assert.IsAssignableFrom<Geometry>(content.Clip);
        // The face in the content's own coordinates: back out through the padding, below the stripe.
        Rect face = clip.Bounds;
        Assert.Equal(-12, face.X, 6);
        Assert.Equal(-3, face.Y, 6);
        Assert.Equal(200, face.Width, 6);
        Assert.Equal(27, face.Height, 6);
        // Its top corners round at 2, one less than the outline's 3.
        Assert.False(clip.FillContains(new Point(-11.8, -2.8)));
        Assert.True(clip.FillContains(new Point(-11.8, -0.8)));
        Assert.True(clip.FillContains(new Point(-9.8, -2.8)));
        Assert.False(clip.FillContains(new Point(187.8, -2.8)));
    });

    [Fact]
    public void InactiveClassicAndBottomRetroTabsLeaveTheirContentUnclipped() => OnSta(() =>
    {
        var inactive = new Grid();
        Tab(new CornerRadius(0), new Thickness(0, 0, 1, 0), inactive);
        Assert.Null(inactive.Clip);

        // 98SE: a 2px corner with no stripe, drawn by Border exactly as before.
        var classic = new Grid();
        Tab(new CornerRadius(2, 2, 0, 0), new Thickness(0), classic);
        Assert.Null(classic.Clip);

        var bottom = new Grid();
        Tab(new CornerRadius(3, 3, 0, 0), new Thickness(0, 3, 0, 0), bottom, retroBottomEdges: true);
        Assert.Null(bottom.Clip);
    });

    [Fact]
    public void FadingSidesRunThePaneEdgeUpBeneathThem() => OnSta(() =>
    {
        Color edge = Color.FromRgb(0, 200, 0), accent = Color.FromRgb(0, 0, 255);
        var tab = Tab(new CornerRadius(3, 3, 0, 0), new Thickness(1, 3, 1, 0), new Grid());
        tab.Background = Brushes.White;
        tab.DividerBrush = new SolidColorBrush(edge);
        tab.BorderBrush = new LinearGradientBrush(accent, Color.FromArgb(0, 0, 0, 255), 90);

        // Just above the foot's flare the accent has all but faded out, and the pane's edge carries
        // on up both sides.
        foreach (int x in new[] { 0, 199 })
        {
            Color foot = Pixel(tab, x, 25);
            Assert.Equal(255, foot.A);
            Assert.True(foot.G > 150 && foot.B < 64, $"Side {x} above the foot is {foot}.");
        }
        // The foot curves out into the card (#528), so the face fills the last row inside the side.
        Assert.Equal(Colors.White, Pixel(tab, 1, 29));

        // A solid ring (the focused pane's) is drawn as it is.
        tab.BorderBrush = new SolidColorBrush(accent);
        Assert.Equal(accent, Pixel(tab, 0, 20));
    });

    [Fact]
    public void ATabOnTheCardsEdgeRunsItsSideStraightDown() => OnSta(() =>
    {
        // #528: the first tab stands on the card's left edge. Its foot used to curve out past the
        // strip, where the viewport clipped the curve, and the face fill cut 4px out of the side.
        Color edge = Color.FromRgb(0, 200, 0);
        var tab = Tab(new CornerRadius(8, 8, 0, 0), new Thickness(1, 1, 1, 0), new Grid());
        tab.Background = Brushes.White;
        tab.BorderBrush = new SolidColorBrush(edge);
        tab.FlareLeft = false;
        foreach (int y in new[] { 25, 26, 27, 28, 29 })
            Assert.Equal(edge, Pixel(tab, 0, y));
        // The right foot still curves out into the card, so the face fills its side column there.
        Assert.Equal(Colors.White, Pixel(tab, 199, 29));
    });

    [Fact]
    public void APaintedFaceClippedToTheTabStillCoversTheCardLineInsideTheCurve() => OnSta(() =>
    {
        // Trash Polka paints the active tab with a brush clipped to the tab's own rectangle, so the
        // face inside the foot's curve, which lies outside the tab, painted nothing and the card's
        // top line ran on under the curve to the tab's side. Out there the face takes the pane color.
        Color pane = Color.FromRgb(200, 0, 0), edge = Color.FromRgb(0, 0, 255), line = Color.FromRgb(0, 200, 0);
        var clipped = new DrawingGroup { ClipGeometry = new RectangleGeometry(new Rect(0, 0, 200, 30)) };
        clipped.Children.Add(new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(-50, 0, 300, 30))));
        var painted = new DrawingBrush(clipped)
        {
            Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top,
            ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 200, 30),
            ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, 200, 30),
        };
        var tab = new RetroTabBorder
        {
            Width = 200, Height = 30, HorizontalAlignment = HorizontalAlignment.Left,
            CornerRadius = new CornerRadius(6, 6, 0, 0), BorderThickness = new Thickness(1, 1, 1, 0),
            BorderBrush = new SolidColorBrush(edge), Background = painted, FlareLeft = false,
        };
        tab.Resources["ContentPaneBrush"] = new SolidColorBrush(pane);
        var host = new Grid { Width = 220, Height = 30, Background = Brushes.Black };
        host.Children.Add(new Border { Height = 1, VerticalAlignment = VerticalAlignment.Bottom, Background = new SolidColorBrush(line) });
        host.Children.Add(tab);
        host.Measure(new Size(220, 30));
        host.Arrange(new Rect(0, 0, 220, 30));

        // The foot is the 6px top corner turned inside out: the side runs straight down to six rows
        // above the last, then curves out and lands on the last row six pixels past the side.
        Assert.Equal(edge, Pixel(host, 199, 23));
        // The last row: the tab's side column, then the face outside it, then the curve landing,
        // then the card line carrying on under the next tab.
        Assert.Equal(Colors.White, Pixel(host, 199, 29));
        foreach (int x in new[] { 200, 201 })
            Assert.Equal(pane, Pixel(host, x, 29));
        Color landing = Pixel(host, 204, 29);
        Assert.True(landing.B > 200 && landing.R < 64, $"The curve's landing is {landing}.");
        Assert.Equal(line, Pixel(host, 205, 29));
    });

    [Fact]
    public void TheFootIsAnArcNotAStaircase() => OnSta(() =>
    {
        // Steve 2026-11-27: the old foot was four rows of hand-placed pixels and read as a straight
        // diagonal. An arc's stroke moves out slowly where it leaves the side and quickly where it
        // lands, so the row where the stroke crosses the 45-degree line sits nearer the bottom.
        Color edge = Color.FromRgb(0, 0, 255);
        var tab = Tab(new CornerRadius(8, 8, 0, 0), new Thickness(1, 1, 1, 0), new Grid());
        tab.Background = Brushes.White;
        tab.BorderBrush = new SolidColorBrush(edge);
        var host = new Grid { Width = 220, Height = 30, Background = Brushes.Black };
        tab.Width = 200;
        tab.HorizontalAlignment = HorizontalAlignment.Left;
        host.Children.Add(tab);
        host.Measure(new Size(220, 30));
        host.Arrange(new Rect(0, 0, 220, 30));

        // Rows counted up from the last one: how far out from the side the stroke is darkest.
        int Out(int up)
        {
            int best = 0, bestBlue = -1;
            for (int dx = 0; dx <= 9; dx++)
            {
                Color c = Pixel(host, 199 + dx, 29 - up);
                int blue = c.B - c.R;
                if (blue > bestBlue) { bestBlue = blue; best = dx; }
            }
            return best;
        }
        // Radius 8: the stroke leaves the side seven rows up and lands seven pixels out.
        Assert.Equal(0, Out(7));
        Assert.Equal(7, Out(0));
        // Halfway up it has barely left the side, which a straight diagonal would have half done.
        Assert.True(Out(4) <= 2, $"Four rows up the stroke is {Out(4)} out.");
    });

    [Fact]
    public void TheSideStopsWhereTheFootsCurveStartsAtEveryAppSize() => OnSta(() =>
    {
        // Steve 2026-11-27: off 100% the outline's straight side ran on down past the row where the foot's curve
        // leaves it, a straight line beside the curve. The side ends where the curve starts, which carries it on.
        Color edge = Color.FromRgb(0, 0, 255);
        var tab = Tab(new CornerRadius(8, 8, 0, 0), new Thickness(1, 1, 1, 0), new Grid());
        tab.Background = Brushes.White;
        tab.BorderBrush = new SolidColorBrush(edge);
        tab.Width = 200;
        tab.HorizontalAlignment = HorizontalAlignment.Left;
        var host = new Grid { Width = 220, Height = 30, Background = Brushes.Black, LayoutTransform = new ScaleTransform(1.25, 1.25) };
        host.Children.Add(tab);
        host.Measure(new Size(275, 37.5));
        host.Arrange(new Rect(0, 0, 275, 37.5));
        var bitmap = new RenderTargetBitmap(275, 38, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(host);
        Color At(int x, int y)
        {
            var pixel = new byte[4];
            bitmap.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
            return Color.FromArgb(pixel[3], pixel[2], pixel[1], pixel[0]);
        }

        // Radius 8 on a 30-row tab: the curve leaves each side at row 22 and is clear of the side column from row 26,
        // device row 32.5 at 125%. Below that the side's columns (device 0-1 on the left, 248-249 on the right) are
        // the face, with none of the outline left.
        for (int y = 33; y <= 36; y++)
            foreach (int x in new[] { 1, 248, 249 })
            {
                Color c = At(x, y);
                Assert.True(c.B - c.R < 24, $"The side runs on below the curve's start at device ({x}, {y}): {c}.");
            }
        // Above the curve the side is still drawn.
        Assert.True(At(249, 20).B > 200, $"The side above the curve is {At(249, 20)}.");
    });

    // Where the side column meets the rest of the face, a pixel is half one and half the other, and the strip showed through as a
    // thin line straight down through the foot. The widths are what a tab gets when its sides are on whole pixels.
    [Theory]
    [InlineData(1.0, 200)]
    [InlineData(1.1, 183)]
    [InlineData(1.25, 209)]
    [InlineData(1.25, 210)]
    [InlineData(1.5, 250)]
    [InlineData(1.5, 251)]
    [InlineData(1.75, 289)]
    [InlineData(1.75, 290)]
    [InlineData(2.0, 330)]
    public void NoLineRunsDownThroughTheFoot(double scale, int pixels) => OnSta(() =>
    {
        var tab = Tab(new CornerRadius(8, 8, 0, 0), new Thickness(1, 1, 1, 0), new Grid());
        tab.Background = Brushes.White;
        tab.BorderBrush = new SolidColorBrush(Color.FromRgb(0, 0, 255));
        tab.Width = pixels / scale;
        tab.Margin = new Thickness(20 / scale, 0, 0, 0);
        tab.HorizontalAlignment = HorizontalAlignment.Left;
        var host = new Grid { Width = 400, Height = 30, Background = Brushes.Black, LayoutTransform = new ScaleTransform(scale, scale) };
        host.Children.Add(tab);
        host.Measure(new Size(400 * scale, 30 * scale));
        host.Arrange(new Rect(0, 0, 400 * scale, 30 * scale));
        var bitmap = new RenderTargetBitmap((int)(400 * scale), (int)(30 * scale), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(host);
        var pixel = new byte[4];
        // From the row where the curve is clear of the side down to the tab's last whole one, inward from each side.
        for (int y = (int)Math.Ceiling(27 * scale); y < (int)(30 * scale); y++)
            for (int off = 0; off <= 4; off++)
                foreach (int x in new[] { 20 + off, 20 + pixels - 1 - off })
                {
                    bitmap.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
                    Assert.True(pixel[0] >= 252 && pixel[1] >= 252 && pixel[2] >= 252, $"({x}, {y}), {off} in from the side, is ({pixel[2]}, {pixel[1]}, {pixel[0]}), not white.");
                }
    });

    // The tab's width in units is seldom whole when the display is scaled. Rounded, the right foot stood up to half a unit off its side.
    [Theory]
    [InlineData(1.25, 205, 206)]
    [InlineData(1.25, 205, 207)]
    [InlineData(1.25, 205, 209)]
    [InlineData(1.5, 249, 248)]
    [InlineData(1.5, 249, 250)]
    [InlineData(1.75, 287, 289)]
    [InlineData(2.0, 330, 331)]
    public void TheRightFootMeetsItsSideAtEveryWidth(double scale, int whole, int pixels) => OnSta(() =>
    {
        int columns = (int)(20 * scale), rows = (int)(30 * scale);
        byte[] expected = Foot(whole), actual = Foot(pixels);
        for (int i = 0; i < expected.Length; i++)
            Assert.True(Math.Abs(expected[i] - actual[i]) <= 3, $"Row {i / 4 / columns}, column {i / 4 % columns}: {expected[i]} on a whole width and {actual[i]} on this one.");

        // The foot with the tab's side always on the same pixel, so only the width's fraction differs.
        byte[] Foot(int wide)
        {
            var tab = Tab(new CornerRadius(8, 8, 0, 0), new Thickness(1, 1, 1, 0), new Grid());
            tab.Background = Brushes.White;
            tab.BorderBrush = new SolidColorBrush(Color.FromRgb(0, 0, 255));
            tab.Width = wide / scale;
            tab.Margin = new Thickness((400 - wide) / scale, 0, 0, 0);
            tab.HorizontalAlignment = HorizontalAlignment.Left;
            var host = new Grid { Width = 400, Height = 30, Background = Brushes.Black, LayoutTransform = new ScaleTransform(scale, scale) };
            host.Children.Add(tab);
            host.Measure(new Size(400 * scale, rows));
            host.Arrange(new Rect(0, 0, 400 * scale, 30 * scale));
            var bitmap = new RenderTargetBitmap((int)(400 * scale), rows, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(host);
            var foot = new byte[columns * rows * 4];
            bitmap.CopyPixels(new Int32Rect(400 - columns / 2, 0, columns, rows), foot, columns * 4, 0);
            return foot;
        }
    });

    [Fact]
    public void BelowTheCurvesStartTheSideIsTheFaceWithNoSeamOffAWholePixel() => OnSta(() =>
    {
        // Steve 2026-11-27: the side column and the stretch beside it were filled apart. Where they met mid-pixel the
        // strip showed through, a dark line straight down beside the curve. Nudged half a device pixel at 125%, the
        // right side column ends on device 250.5, so that pixel is half side column and half beside it.
        var tab = Tab(new CornerRadius(8, 8, 0, 0), new Thickness(1, 1, 1, 0), new Grid());
        tab.Background = Brushes.White;
        tab.BorderBrush = new SolidColorBrush(Color.FromRgb(0, 0, 255));
        tab.Width = 200;
        tab.Margin = new Thickness(0.4, 0, 0, 0);
        tab.HorizontalAlignment = HorizontalAlignment.Left;
        var host = new Grid { Width = 220, Height = 30, Background = Brushes.Black, LayoutTransform = new ScaleTransform(1.25, 1.25) };
        host.Children.Add(tab);
        host.Measure(new Size(275, 37.5));
        host.Arrange(new Rect(0, 0, 275, 37.5));
        var bitmap = new RenderTargetBitmap(275, 38, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(host);
        var pixel = new byte[4];
        // Device rows 34-36 are below where the curve leaves the side and clear of the curve at device column 250.
        for (int y = 34; y <= 36; y++)
        {
            bitmap.CopyPixels(new Int32Rect(250, y, 1, 1), pixel, 4, 0);
            Assert.True(pixel[0] >= 235 && pixel[1] >= 235 && pixel[2] >= 235,
                $"The face beside the side at device (250, {y}) is ({pixel[2]}, {pixel[1]}, {pixel[0]}), not white.");
        }
    });

    [Theory]
    [InlineData(false, false, false, 3, 3, 6, 6)]
    [InlineData(true, false, false, 0, 3, 6, 6)]
    [InlineData(false, true, false, 3, 0, 6, 6)]
    [InlineData(true, true, false, 0, 0, 6, 6)]
    [InlineData(true, false, true, 6, 6, 3, 0)]
    [InlineData(false, true, true, 6, 6, 0, 3)]
    public void CardCornersAtTheTabBandTakeTheTabRadiusUnlessTheActiveTabSitsOverThem(
        bool firstActive, bool lastActive, bool bottom, double topLeft, double topRight, double bottomRight, double bottomLeft)
    {
        Assert.Equal(new CornerRadius(topLeft, topRight, bottomRight, bottomLeft),
            CardCorners.AtTabBand(6, 3, firstActive, lastActive, bottom));
    }

    [Fact]
    public void CardCornersNeverRoundMoreThanTheCard()
    {
        Assert.Equal(new CornerRadius(2, 2, 2, 2), CardCorners.AtTabBand(2, 3, false, false, false));
        Assert.Equal(new CornerRadius(0), CardCorners.AtTabBand(0, 2, false, false, true));
    }

    [Fact]
    public void CardContentClipRoundsEachCornerOnePixelInsideTheCard() => OnSta(() =>
    {
        Geometry clip = CardCorners.ContentClip(new Size(100, 50), new CornerRadius(0, 3, 6, 6));

        Assert.True(clip.FillContains(new Point(0.2, 0.2)));        // square under the active first tab
        Assert.False(clip.FillContains(new Point(99.8, 0.2)));      // 2, inside the band's 3
        Assert.True(clip.FillContains(new Point(99.8, 2.2)));
        Assert.False(clip.FillContains(new Point(0.6, 49.4)));      // 5, inside the card's 6
        Assert.True(clip.FillContains(new Point(0.6, 44.8)));
    });

    [Fact]
    public void BottomRetroTabOnThePageEdgeCarriesThePagesLeftBorderDown() => OnSta(() =>
    {
        Color gray = Color.FromRgb(0x80, 0x80, 0x80), inner = Color.FromRgb(0xdf, 0xdf, 0xdf), face = Color.FromRgb(0xc0, 0xc0, 0xc0);
        RetroTabBorder Edge(bool pageEdge)
        {
            var tab = Tab(new CornerRadius(0), new Thickness(0), new Grid(), retroBottomEdges: true);
            tab.Resources["BevelLightBrush"] = Brushes.White;
            tab.Resources["BevelDarkBrush"] = new SolidColorBrush(gray);
            tab.Resources["BevelOuterDarkBrush"] = Brushes.Black;
            tab.Resources["BevelInnerLightBrush"] = new SolidColorBrush(inner);
            tab.Resources["BackgroundBrush"] = new SolidColorBrush(face);
            tab.Background = new SolidColorBrush(face);
            tab.PageEdgeLeft = pageEdge;
            return tab;
        }

        // The edges are drawn in screen orientation under a flip, so screen row r lands on row 29 - r here.
        var plain = Edge(false);
        Assert.Equal(Colors.White, Pixel(plain, 0, 29 - 10));
        Assert.Equal(face, Pixel(plain, 1, 29 - 10));

        // The selected tab on the page's left edge continues the page's gray rule, white and #dfdfdf
        // columns straight down instead of starting its own white highlight one column out.
        var edge = Edge(true);
        foreach (int row in new[] { 0, 10, 27 })
        {
            Assert.Equal(gray, Pixel(edge, 0, 29 - row));
            Assert.Equal(Colors.White, Pixel(edge, 1, 29 - row));
            Assert.Equal(inner, Pixel(edge, 2, 29 - row));
        }
        // The gray rule turns into the foot's #808080 line on the diagonal, under the cut corner.
        Assert.Equal(gray, Pixel(edge, 1, 29 - 28));
        Assert.Equal(gray, Pixel(edge, 2, 29 - 28));
        Assert.Equal(Colors.Black, Pixel(edge, 2, 29 - 29));
    });

    private static RetroTabBorder Tab(CornerRadius corners, Thickness border, UIElement content, bool retroBottomEdges = false)
    {
        var tab = new RetroTabBorder
        {
            CornerRadius = corners,
            BorderThickness = border,
            Padding = new Thickness(12, 3, 5, 3),
            RetroBottomEdges = retroBottomEdges,
            Child = content,
        };
        tab.Measure(new Size(200, 30));
        tab.Arrange(new Rect(0, 0, 200, 30));
        return tab;
    }

    private static Color Pixel(FrameworkElement element, int x, int y)
    {
        element.Measure(new Size(element.ActualWidth, element.ActualHeight));
        element.Arrange(new Rect(0, 0, element.ActualWidth, element.ActualHeight));
        var bitmap = new RenderTargetBitmap((int)element.ActualWidth, (int)element.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);
        var pixel = new byte[4];
        bitmap.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
        return Color.FromArgb(pixel[3], pixel[2], pixel[1], pixel[0]);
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
        if (failure is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
