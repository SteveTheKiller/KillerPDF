using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using KillerPDF.Controls;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>What waits for a fade to end always hears it, however soon the fade follows the one before. A card or dialog that never
/// hears it stays up unseen and takes the clicks. In a source that is never shown.</summary>
[Collection(nameof(ThemeStandInTests))]
public sealed class QuickFadeTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFadeOutRightAfterTheFadeInSaysOnceThatItIsOver(bool animated)
    {
        int lost = 0, inside = 0, twice = 0;
        const int tries = 60;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                Anim.Enabled = animated;
                var part = new Border { Width = 50, Height = 50 };
                using var source = new HwndSource(new HwndSourceParameters("QuickFade", 100, 100) { ParentWindow = new IntPtr(-3), WindowStyle = 0 }) { RootVisual = part };   // a message window, which is never on screen
                for (int n = 0; n < tries; n++)
                {
                    int told = 0;
                    part.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, Anim.Length()));
                    if (n % 5 is int step and > 0) Pump(step * 5);
                    var fade = new DoubleAnimation(part.Opacity, 0, Anim.Length());
                    AnimationEnd.WhenOver(fade, () => told++);
                    part.BeginAnimation(UIElement.OpacityProperty, fade);
                    if (told > 0) inside++;
                    for (int wait = 0; wait < 40 && told == 0; wait++) Pump(15);
                    Pump(15);
                    if (told == 0) lost++;
                    if (told > 1) twice++;
                }
            }
            catch (Exception ex) { failure = ex; }
            finally { Anim.Enabled = true; Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
        Assert.True(lost == 0 && inside == 0 && twice == 0, $"Of {tries}: {lost} never heard it, {inside} heard it inside the call, {twice} heard it twice.");
    }

    /// <summary>With animations off a fade has no length, and in a window on screen up to one in three that began right after another
    /// never said it was over. Here its clock never runs at all.</summary>
    [Fact]
    public void WithAnimationsOffTheEndDoesNotWaitForTheClock()
    {
        int told = 0, inside = -1;
        var thread = new Thread(() =>
        {
            Anim.Enabled = false;
            AnimationEnd.WhenOver(new DoubleAnimation(1, 0, Anim.Length()), () => told++);
            inside = told;
            Pump(30);
            Anim.Enabled = true;
            Dispatcher.CurrentDispatcher.InvokeShutdown();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Equal((0, 1), (inside, told));
    }

    /// <summary>SOURCE PIN: these leave a card, a dialog or a mode switch hanging when the end of their animation is never heard.</summary>
    [Fact]
    public void WhatHangsWithoutItsEndAsksTheSwitchForIt()
    {
        string? root = AppContext.BaseDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, "KillerPDF.csproj"))) root = Path.GetDirectoryName(root);
        Assert.NotNull(root);
        foreach (string file in new[] { "Shell/SettingsPanel.cs", "Shell/FullScreen.cs", "Shell/ToolSelection.cs", "Shell/WindowChrome.cs", "Shell/Search.cs", "Shell/Signing.cs",
                     "Controls/WindowFx.cs", "Controls/Viewer/PdfViewer.Viewport.cs", "Controls/Viewer/PdfViewer.TabStrip.cs" })
        {
            string text = File.ReadAllText(Path.Combine(root, file));
            Assert.Contains("AnimationEnd.WhenOver(", text);
            Assert.DoesNotContain(".Completed +=", text);
        }
    }

    private static void Pump(int ms)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(ms), DispatcherPriority.Background, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }
}
