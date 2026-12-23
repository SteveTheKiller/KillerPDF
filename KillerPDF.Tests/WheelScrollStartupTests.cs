using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KillerFamily.Controls;
using Xunit;

namespace KillerPDF.Tests;

// A fast spin sends several wheel turns before a view is laid out again. Stock WPF counts each from the offset the view
// last reported, so all but one were lost. WheelScroll counts every one, once the app has registered it.
public sealed class WheelScrollStartupTests
{
    // SOURCE PIN: App is not compiled into this project. Startup registers the step before any window can open, the
    // install dialogs and the startup check's window included.
    [Fact]
    public void TheAppRegistersTheFamilyWheelStepBeforeAnyWindow()
    {
        string beforeAnyWindow = ShellSource.Between(ShellSource.Read("App.xaml.cs"), "protected override void OnStartup(", "if (IsStartupSmoke)");
        Assert.Contains("KillerFamily.Controls.WheelScroll.Register();", beforeAnyWindow);
    }

    // SOURCE PIN: the Outlines tree and the other sidebar trees hand the wheel on to the view around them.
    [Fact]
    public void TheSidebarTreesCountEveryTurn()
    {
        string scroll = ShellSource.Between(ShellSource.Read("Shell", "SidebarLayout.cs"), "private void ScrollSidebarTree(", "// A mouse wheel has no sideways motion");
        Assert.Contains("WheelScroll.By(", scroll);
        Assert.DoesNotContain("ScrollToVerticalOffset", scroll);
        Assert.DoesNotContain("ScrollToHorizontalOffset", scroll);
    }

    // SOURCE PIN: a page list laid out as a strip goes sideways, as far a turn as before.
    [Fact]
    public void ThePageStripCountsEveryTurn()
    {
        string strip = ShellSource.Between(ShellSource.Read("Shell", "SidebarLayout.cs"), "private void PageList_StripWheel(", "e.Handled = true;");
        Assert.Contains("WheelScroll.By(sv, -e.Delta, sideways: true);", strip);
    }

    [Fact]
    public void ThreeTurnsBeforeALayoutMoveAPixelScrolledListThreeSteps() => OnSta(() =>
    {
        WheelScroll.Register();
        var view = new ScrollViewer { Content = new Border { Height = 5000 } };
        Layout(view);
        for (int i = 0; i < 3; i++) Turn(view, -120);
        Layout(view);
        double notch = SystemParameters.WheelScrollLines < 0 ? 160 : 40 * SystemParameters.WheelScrollLines;
        Assert.Equal(3 * notch, view.VerticalOffset);
    });

    // Controls that take the wheel's preview, such as the page view, the zoom box and the sliders, keep it to themselves.
    [Fact]
    public void AWheelAControlHasTakenDoesNotScrollTheViewAroundIt() => OnSta(() =>
    {
        WheelScroll.Register();
        var inside = new Border { Height = 5000 };
        inside.PreviewMouseWheel += (_, e) => e.Handled = true;
        var view = new ScrollViewer { Content = inside };
        Layout(view);
        Turn(inside, -120);
        Layout(view);
        Assert.Equal(0, view.VerticalOffset);
    });

    private static void Turn(UIElement on, int delta)
    {
        var preview = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, delta) { RoutedEvent = UIElement.PreviewMouseWheelEvent };
        on.RaiseEvent(preview);
        if (!preview.Handled) on.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, delta) { RoutedEvent = UIElement.MouseWheelEvent });
    }

    private static void Layout(ScrollViewer view)
    {
        view.Measure(new Size(200, 200));
        view.Arrange(new Rect(0, 0, 200, 200));
        view.UpdateLayout();
    }

    private static void OnSta(Action body)
    {
        Exception? failure = null;
        var thread = new Thread(() => { try { body(); } catch (Exception ex) { failure = ex; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
