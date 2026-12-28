using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerPDF.Controls;
using Xunit;

namespace KillerPDF.Tests;

public sealed class AppScaleLettersTests
{
    // The property's own value is right again after a clear. What WPF draws with is what it handed to the visual.
    [Fact]
    public void LettersAreTheWindowsOwnAgainAfterAnotherAppSize() => RunSta(() =>
    {
        var toolbar = new Border();
        TextRenderingMode Drawn() => (TextRenderingMode)typeof(Visual)
            .GetProperty("VisualTextRenderingMode", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(toolbar)!;

        ScaledDialogFit.SmoothLetters(toolbar, 1.5);
        Assert.Equal(TextRenderingMode.Grayscale, Drawn());

        ScaledDialogFit.SmoothLetters(toolbar, 1);
        Assert.Equal(TextRenderingMode.Auto, Drawn());
        Assert.Equal(DependencyProperty.UnsetValue, toolbar.ReadLocalValue(TextOptions.TextRenderingModeProperty));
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
