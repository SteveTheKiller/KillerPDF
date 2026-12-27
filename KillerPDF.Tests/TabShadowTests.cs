using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using KillerPDF.Controls;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>The page's shadow (PaneShade) runs around the open document tab too. Drawn in a source that is never shown.</summary>
public sealed class TabShadowTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ThePagesShadowRunsAroundTheOpenTab(bool below) => OnSta(() =>
    {
        Func<int, int, byte> open = Draw(open: true, below), closed = Draw(open: false, below);
        int middle = below ? 125 : 25;   // halfway up the tab, clear of its corners and its foot
        // Beside the tab it is as dark as beside the page, on both sides, and white again out of its reach.
        for (int away = 1; away <= 6; away++)
        {
            byte page = open(40 - away, 80);
            Assert.InRange(page, 0, 250);
            Assert.InRange(open(100 - away, middle), page - 3, page + 3);
            Assert.InRange(open(199 + away, middle), page - 3, page + 3);
        }
        Assert.Equal(255, open(80, middle));
        // A closed tab casts nothing.
        Assert.Equal(255, closed(97, middle));
        Assert.Equal(255, closed(202, middle));
    });

    // A page at 40,40 to 260,110 with a tab 100 to 200 standing on it, or hanging from it turned over as the app's template does.
    private static Func<int, int, byte> Draw(bool open, bool below)
    {
        var shade = new PaneShade { Margin = new Thickness(40, 40, 0, 0), Width = 220, Height = 70, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var page = new Border { Margin = shade.Margin, Width = 220, Height = 70, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Background = Brushes.White };
        var tab = new RetroTabBorder
        {
            Margin = new Thickness(100, below ? 110 : 10, 0, 0), Width = 100, Height = 30, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Background = open ? Brushes.White : Brushes.Transparent, BorderBrush = Brushes.White, Child = new Grid(), RenderTransformOrigin = new Point(0.5, 0.5),
            CornerRadius = open ? new CornerRadius(6, 6, 0, 0) : new CornerRadius(0), BorderThickness = open ? new Thickness(1, 1, 1, 0) : new Thickness(0, 0, 1, 0),
            RenderTransform = below ? new ScaleTransform(1, -1) : Transform.Identity,
        };
        var root = new Grid { Width = 300, Height = 150, Background = Brushes.White, Children = { shade, page, tab } };
        root.Resources["PaneShadowEffect"] = new DropShadowEffect { Color = Colors.Black, BlurRadius = 16, ShadowDepth = 5, Direction = 270, Opacity = 0.6 };
        root.Resources["PaneShadowOpacity"] = 0.6;
        root.Resources["ContentPaneBrush"] = Brushes.White;
        using var source = new HwndSource(new HwndSourceParameters("TabShadow", 300, 150) { ParentWindow = new IntPtr(-3), WindowStyle = 0 }) { RootVisual = root };   // a message window, never on screen
        root.Measure(new Size(300, 150));
        root.Arrange(new Rect(0, 0, 300, 150));
        root.UpdateLayout();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        root.UpdateLayout();
        var bitmap = new RenderTargetBitmap(300, 150, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var bytes = new byte[300 * 150 * 4];
        bitmap.CopyPixels(bytes, 1200, 0);
        return (x, y) => bytes[(y * 300 + x) * 4];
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
