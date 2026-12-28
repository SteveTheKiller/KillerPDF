using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerFamily.Windowing;
using Xunit;

namespace KillerPDF.Tests;

// Every dialog takes the app's size from the window it opens over, and grows no further than its screen. The windows here
// are built the way each kind of dialog builds its own and never shown.
public sealed class DialogScaleTests
{
    private static readonly Size Screen = new(1920, 1032);

    private static double Drawn(FrameworkElement content) =>
        content.LayoutTransform is ScaleTransform transform && transform.ScaleX == transform.ScaleY ? transform.ScaleX : 1;

    private static void Apply(Window dialog, FrameworkElement content, double scale, bool ownSize = false) =>
        DialogScale.Apply(dialog, content, scale, ownSize, shrinks: false, _ => Screen);

    // The password, text and lines prompts have a fixed width and are as tall as their content.
    [Fact]
    public void AFixedWidthPromptGrowsWithTheScale() => RunSta(() =>
    {
        var prompt = new Window { Width = 380, SizeToContent = SizeToContent.Height };
        var content = new Grid();

        Apply(prompt, content, 2.5);

        Assert.Equal((2.5, 380 * 2.5), (Drawn(content), prompt.Width));
    });

    // The choice dialogs size to their content between a minimum and a maximum width.
    [Fact]
    public void AChoiceDialogsWidthLimitsGrowWithTheScale() => RunSta(() =>
    {
        var choices = new Window { MinWidth = 380, MaxWidth = 800, SizeToContent = SizeToContent.WidthAndHeight };
        var content = new Grid();

        Apply(choices, content, 2.5);

        Assert.True(double.IsNaN(choices.Width));
        Assert.Equal((2.5, 380 * 2.5, Screen.Width), (Drawn(content), choices.MinWidth, choices.MaxWidth));
    });

    [Fact]
    public void ADialogOfAFixedSizeGrowsBothWays() => RunSta(() =>
    {
        var dialog = new Window { Width = 480, Height = 320, MinWidth = 400, MinHeight = 300 };
        var content = new Grid();

        Apply(dialog, content, 1.5);

        Assert.Equal((720.0, 480.0, 600.0, 450.0), (dialog.Width, dialog.Height, dialog.MinWidth, dialog.MinHeight));
    });

    [Theory]
    [InlineData(1000, 600)]
    [InlineData(500, 900)]
    public void ADialogStopsGrowingAtTheEdgeOfItsScreen(double width, double height) => RunSta(() =>
    {
        var dialog = new Window { Width = width, Height = height };
        var content = new Grid();

        Apply(dialog, content, 2.5);

        double fits = Math.Min(Screen.Width / width, Screen.Height / height);
        Assert.Equal(fits, Drawn(content), 3);
        Assert.True(dialog.Width <= Screen.Width + .01 && dialog.Height <= Screen.Height + .01);
    });

    [Fact]
    public void ADialogAsTallAsItsContentStopsWhereItsButtonsWouldLeaveTheScreen() => RunSta(() =>
    {
        var dialog = new Window { Width = 400, SizeToContent = SizeToContent.Height };
        var content = new Grid();
        content.Children.Add(new Border { Height = 600 });

        Apply(dialog, content, 2.5);

        Assert.InRange(Drawn(content), 1.6, Screen.Height / 600);
    });

    // A dialog that says how tall it may get scrolls beyond that, so only its width counts.
    [Fact]
    public void ADialogThatScrollsKeepsTheWholeScale() => RunSta(() =>
    {
        var dialog = new Window { Width = 400, MaxHeight = 700, SizeToContent = SizeToContent.Height };
        var content = new Grid();
        content.Children.Add(new Border { Height = 5000 });

        Apply(dialog, content, 2.5);

        Assert.Equal((2.5, Screen.Height), (Drawn(content), dialog.MaxHeight));
    });

    [Fact]
    public void AScreenTooSmallForTheDialogNeverMakesItSmallerThanItWas() => RunSta(() =>
    {
        var dialog = new Window { Width = 2400, Height = 1200 };
        var content = new Grid();

        Apply(dialog, content, 2.5);

        Assert.Equal((1.0, 2400.0, 1200.0), (Drawn(content), dialog.Width, dialog.Height));
    });

    [Fact]
    public void ASmallAppSizeMakesTheDialogSmaller() => RunSta(() =>
    {
        var dialog = new Window { Width = 400, Height = 300 };
        var content = new Grid();

        Apply(dialog, content, .8);

        Assert.Equal((.8, 320.0, 240.0), (Drawn(content), dialog.Width, dialog.Height));
    });

    // A page window opens at the size it was left at, which was drawn at the app's size already.
    [Fact]
    public void ADialogThatKeepsItsOwnSizeIsNotMadeLarger() => RunSta(() =>
    {
        var dialog = new Window { Width = 1500, Height = 900, MinWidth = 640 };
        var content = new Grid();

        Apply(dialog, content, 2, ownSize: true);

        Assert.Equal((2.0, 1500.0, 900.0, 640.0), (Drawn(content), dialog.Width, dialog.Height, dialog.MinWidth));
    });

    [Fact]
    public void AskingTwiceDoesNotGrowItTwice() => RunSta(() =>
    {
        var dialog = new Window { Width = 400, Height = 300 };
        var content = new Grid();

        Apply(dialog, content, 1.5);
        Apply(dialog, content, 1.5);
        Assert.Equal((1.5, 600.0, 450.0), (Drawn(content), dialog.Width, dialog.Height));

        Apply(dialog, content, 2, ownSize: true);
        Assert.Equal((2.0, 400.0, 300.0), (Drawn(content), dialog.Width, dialog.Height));
    });

    [Fact]
    public void AtTheNormalSizeNothingChanges() => RunSta(() =>
    {
        var prompt = new Window { Width = 380, MinWidth = 300, MaxWidth = 700 };
        var content = new Grid();

        Apply(prompt, content, 1);

        Assert.Same(Transform.Identity, content.LayoutTransform);
        Assert.Equal((380.0, 300.0, 700.0), (prompt.Width, prompt.MinWidth, prompt.MaxWidth));
        Assert.Equal(DependencyProperty.UnsetValue, content.ReadLocalValue(TextOptions.TextFormattingModeProperty));
    });

    [Fact]
    public void ADialogReadsTheSizeOfTheWindowItOpensOver() => RunSta(() =>
    {
        Window main = new(), other = new();
        try
        {
            DialogScale.SetAppSize(main, 1.5);
            DialogScale.SetAppSize(other, .7);
            Assert.Equal(1.5, DialogScale.Of(main));
            Assert.Equal(.7, DialogScale.Of(other));
            // One without an owner takes the size the app said last.
            Assert.Equal(.7, DialogScale.Of(null));
        }
        finally { DialogScale.SetAppSize(main, 1); }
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
        if (error is not null)
            ExceptionDispatchInfo.Capture(error).Throw();
    }
}
