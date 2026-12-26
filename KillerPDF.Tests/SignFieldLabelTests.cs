using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerPDF.Controls;
using Xunit;

namespace KillerPDF.Tests;

// The word on an empty signature field was 12 canvas units tall whatever the page's scale, which made it a
// speck. It is laid out here without a window.
public sealed class SignFieldLabelTests
{
    // Field sizes in points, and what the letters should measure in points at any scale.
    [Theory]
    [InlineData("Sign", 200, 50, 1)]
    [InlineData("Sign", 200, 50, 3.3)]
    [InlineData("Sign", 200, 50, 6)]
    public void TheWordIsAsLargeAsTheTextAroundIt(string text, double width, double height, double scale) => OnSta(() =>
        Assert.InRange(Shown(text, width * scale, height * scale, scale).Height / scale, 14, 22));

    [Theory]
    [InlineData("Sign", 60, 12, 3.3)]
    [InlineData("Signieren und bestätigen", 40, 30, 3.3)]
    [InlineData("Initial", 18, 18, 3.3)]
    public void TheWholeWordFitsASmallField(string text, double width, double height, double scale) => OnSta(() =>
    {
        Size shown = Shown(text, width * scale, height * scale, scale);
        Assert.True(shown.Width <= width * scale + 0.5 && shown.Height <= height * scale + 0.5, $"{shown} in {width * scale} x {height * scale}");
        Assert.True(shown.Height / scale > 3);
    });

    [Fact]
    public void TheViewersFieldUsesIt()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "KillerPDF.csproj"))) root = Path.GetDirectoryName(root)!;
        Assert.Contains("SignFieldLabel.Build(", File.ReadAllText(Path.Combine(root, "Controls", "Viewer", "PdfViewer.Forms.cs")));
    }

    private static Size Shown(string text, double width, double height, double scale)
    {
        Viewbox label = SignFieldLabel.Build(text, height, scale, Brushes.Black);
        var zone = new Border { Width = width, Height = height, Child = label };
        zone.Measure(new Size(width, height));
        zone.Arrange(new Rect(0, 0, width, height));
        var word = (TextBlock)label.Child;
        return word.TransformToAncestor(zone).TransformBounds(new Rect(word.RenderSize)).Size;
    }

    private static void OnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() => { try { action(); } catch (Exception error) { failure = error; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
