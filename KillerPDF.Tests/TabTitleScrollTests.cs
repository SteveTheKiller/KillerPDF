using System.Threading;
using System.Windows;
using System.Windows.Controls;
using KillerPDF.Controls;
using Xunit;

namespace KillerPDF.Tests;

// A tab title too long for its tab shows its beginning and loses its end, whichever way the window reads.
public sealed class TabTitleScrollTests
{
    private const double TabWidth = 120;

    [Theory]
    [InlineData("Quarterly maintenance report for the whole building.pdf", FlowDirection.RightToLeft, "left")]
    [InlineData("Quarterly maintenance report for the whole building.pdf", FlowDirection.LeftToRight, "left")]
    [InlineData("2026 maintenance report for the whole building and its grounds.pdf", FlowDirection.RightToLeft, "left")]
    [InlineData("דוח תחזוקה רבעוני עבור כל הבניין והשטחים שסביבו", FlowDirection.LeftToRight, "right")]
    [InlineData("דוח תחזוקה רבעוני עבור כל הבניין והשטחים שסביבו", FlowDirection.RightToLeft, "right")]
    public void ACutOffTitleShowsItsBeginning(string text, FlowDirection window, string start)
    {
        (Rect title, Rect clip) = Place(text, window);
        Assert.True(title.Width > clip.Width, $"the title is {title.Width} wide and fits");
        if (start == "left") Assert.Equal(clip.Left, title.Left, 0.5);
        else Assert.Equal(clip.Right, title.Right, 0.5);
    }

    [Theory]
    [InlineData(FlowDirection.RightToLeft)]
    [InlineData(FlowDirection.LeftToRight)]
    public void ATitleThatFitsKeepsItsPlaceInTheTab(FlowDirection window)
    {
        (Rect title, Rect clip) = Place("a.pdf", window);
        if (window == FlowDirection.RightToLeft) Assert.Equal(clip.Right, title.Right, 0.5);
        else Assert.Equal(clip.Left, title.Left, 0.5);
    }

    // Save As renames an open tab: the title's own length changes while its clip stays as wide as it was.
    [Fact]
    public void ATitleRenamedToALongerOneShowsItsBeginning()
    {
        (Rect title, Rect clip) = Place("a.pdf", FlowDirection.RightToLeft,
            renamed: "Quarterly maintenance report for the whole building.pdf");
        Assert.True(title.Width > clip.Width, $"the title is {title.Width} wide and fits");
        Assert.Equal(clip.Left, title.Left, 0.5);
    }

    [Fact]
    public void ATitleRenamedToAShorterOneTakesItsPlaceInTheTabAgain()
    {
        (Rect title, Rect clip) = Place("Quarterly maintenance report for the whole building.pdf", FlowDirection.RightToLeft, renamed: "a.pdf");
        Assert.Equal(clip.Right, title.Right, 0.5);
    }

    /// <summary>Where the title and its clip land on screen, measured from the left whatever the window's direction.</summary>
    private static (Rect Title, Rect Clip) Place(string text, FlowDirection window, string? renamed = null)
    {
        Rect titleAt = default, clipAt = default;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var title = new TextBlock { Text = text, FontSize = 12 };
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(title);
                var clip = new Border { ClipToBounds = true, Child = row };
                var tab = new Border { Width = TabWidth, Height = 24, Child = clip, FlowDirection = window };
                TabTitleScroll.SetHoverSource(clip, tab);
                var screen = new Grid { FlowDirection = FlowDirection.LeftToRight };
                screen.Children.Add(tab);
                screen.Measure(new Size(400, 40));
                screen.Arrange(new Rect(0, 0, 400, 40));
                screen.UpdateLayout();
                if (renamed != null)
                {
                    title.Text = renamed;
                    screen.UpdateLayout();
                }
                titleAt = title.TransformToAncestor(screen).TransformBounds(new Rect(title.RenderSize));
                clipAt = clip.TransformToAncestor(screen).TransformBounds(new Rect(clip.RenderSize));
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
        return (titleAt, clipAt);
    }
}
