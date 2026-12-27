using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using KillerFamily.Compat;
using System.Windows;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;
using Point = Avalonia.Point;
using Window = Avalonia.Controls.Window;

namespace KillerPDF.Linux.Tests;

/// <summary>A place in one part of the window is found in another one that doesn't hold it, when one of them is scaled. The toolkit
/// takes the two halves of the way in the wrong order.</summary>
public sealed class PlaceBetweenPartsTests
{
    [Fact]
    public void APlaceIsRightBetweenTwoPartsWhenOneIsScaled() => Run(() =>
    {
        // The page starts at 40,60. The bar starts at 10,20 and is drawn at 125%.
        var page = new Border { Width = 100, Height = 80, Margin = new Avalonia.Thickness(40, 60, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var bar = new Border { Width = 100, Height = 20, Margin = new Avalonia.Thickness(10, 20, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            RenderTransformOrigin = RelativePoint.TopLeft, RenderTransform = new ScaleTransform(1.25, 1.25) };
        var window = new Window { Width = 300, Height = 200, Content = new Panel { Children = { page, bar } } };
        try
        {
            window.Show();
            Wait(200);
            // 10,20 on the page is 50,80 in the window, which is 40,60 from the bar's start, and 32,48 of the bar's larger units.
            foreach (Point found in new[] { page.TranslatePoint(new Point(10, 20), bar), page.TransformToVisual(bar).Transform(new Point(10, 20)) })
            {
                Assert.Equal(32, found.X, 3);
                Assert.Equal(48, found.Y, 3);
            }
            Point back = bar.TranslatePoint(new Point(32, 48), page);
            Assert.Equal(10, back.X, 3);
            Assert.Equal(20, back.Y, 3);
        }
        finally { window.Close(); }
    });
}
