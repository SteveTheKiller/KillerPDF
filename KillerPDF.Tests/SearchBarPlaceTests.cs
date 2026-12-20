using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerPDF.Controls;
using KillerPDF.Features;
using Xunit;

namespace KillerPDF.Tests;

// The floating tool options bar is drawn over the whole document area, so the find bar in that area cannot be put in
// front of it: it stands below it instead, and goes back when the options bar is gone. The document area is 600 by 400
// and the find bar 300 by 40, at the top right as it opens. Nothing here is shown.
public sealed class SearchBarPlaceTests
{
    private sealed record Pane(ToolOptionsDock Dock, Grid Area, Border Find)
    {
        internal void Lay(double width = 600, double height = 400)
        {
            Dock.Measure(new Size(width, height));
            Dock.Arrange(new Rect(0, 0, width, height));
            Dock.UpdateLayout();
        }

        internal Rect At(FrameworkElement child) =>
            child.TransformToAncestor(Dock).TransformBounds(new Rect(0, 0, child.ActualWidth, child.ActualHeight));
    }

    private static Pane Open(FlowDirection flow = FlowDirection.LeftToRight)
    {
        var find = new Border
        {
            Width = 300, Height = 40, Margin = new Thickness(284, 6, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top
        };
        var area = new Grid();
        area.Children.Add(find);
        var pane = new Pane(new ToolOptionsDock { Floating = true, Document = area, FlowDirection = flow }, area, find);
        SearchBarPlace.Follow(find, area, pane.Dock);
        pane.Lay();
        return pane;
    }

    private static Border Options(double width = 400) => new() { Width = width, Height = 30, Child = new Button() };

    [Theory]
    [InlineData(FlowDirection.LeftToRight)]
    [InlineData(FlowDirection.RightToLeft)]
    public void AFloatingOptionsBarMovesFindBelowItAndBackWhenItIsGone(FlowDirection flow) => RunSta(() =>
    {
        var pane = Open(flow);
        Rect before = pane.At(pane.Find);
        Assert.Equal(6, before.Top);

        var bar = Options();
        pane.Dock.Bar = bar;
        pane.Lay();
        Assert.Equal(new Point(before.Left, 34), pane.At(pane.Find).TopLeft);
        Assert.Equal(30, pane.At(bar).Bottom);

        pane.Dock.Bar = null;
        pane.Lay();
        Assert.Equal(before, pane.At(pane.Find));
    });

    [Fact]
    public void AMinimizedOptionsBarOnlyTakesItsStrip() => RunSta(() =>
    {
        var pane = Open();
        pane.Dock.Bar = Options();
        pane.Dock.Minimized = true;
        pane.Lay();
        Assert.Equal(14, pane.At(pane.Find).Top);
    });

    [Fact]
    public void AnOptionsBarBesideFindOrDockedAboveThePageLeavesItAlone() => RunSta(() =>
    {
        var pane = Open();
        pane.Dock.Bar = Options(200);
        pane.Dock.CenterFraction = 0;
        pane.Lay();
        Assert.Equal(new Point(284, 6), pane.At(pane.Find).TopLeft);

        pane.Dock.CenterFraction = 0.5;
        pane.Lay();
        Assert.Equal(new Point(284, 34), pane.At(pane.Find).TopLeft);

        // Docked, the options bar's 30 is above the document area and Find keeps its place in the area.
        pane.Dock.Floating = false;
        pane.Lay();
        Assert.Equal(new Point(284, 36), pane.At(pane.Find).TopLeft);
    });

    [Fact]
    public void DraggedOffTheOptionsBarFindStaysWhereItWasPut() => RunSta(() =>
    {
        var pane = Open();
        pane.Dock.Bar = Options();
        pane.Lay();
        pane.Find.Margin = new Thickness(50, 200, 0, 0);
        pane.Lay();
        Assert.Equal(new Point(50, 200), pane.At(pane.Find).TopLeft);
        pane.Dock.Bar = null;
        pane.Lay();
        Assert.Equal(new Point(50, 200), pane.At(pane.Find).TopLeft);
    });

    [Fact]
    public void ANarrowerPanePullsFindBackInside() => RunSta(() =>
    {
        var pane = Open();
        pane.Dock.Bar = Options(250);
        pane.Lay(360);
        Assert.Equal(new Rect(60, 34, 300, 40), pane.At(pane.Find));
    });

    private static void RunSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception exception) { error = exception; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
    }
}
