using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using KillerPDF.Controls;
using KillerPDF.Services;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;

namespace KillerPDF.Linux.Tests;

/// <summary>A tab that opens fades in, and one that closes fades out before the others slide over. At rest the strip looks as it does without any of it.</summary>
public sealed class TabMotionTests
{
    [Fact]
    public void AClosedTabFadesOutAndTheOthersSlideOver() => With(4, (window, viewer) =>
    {
        PdfViewer.DocumentSession[] tabs = [.. viewer.SessionsRef];
        Control closing = Tab(viewer, tabs[1]), after = Tab(viewer, tabs[2]);
        viewer.CloseTabExt(tabs[1]);
        Wait(60);
        Assert.Contains(tabs[1], viewer.SessionsRef);
        Assert.InRange(closing.Opacity, 0.01, 0.99);
        bool slid = false;
        for (int i = 0; i < 40; i++) { Wait(15); slid |= after.RenderTransform is { } move && Math.Abs(move.Value.M31) > 1; }
        Assert.DoesNotContain(tabs[1], viewer.SessionsRef);
        Assert.True(slid);
        Assert.Null(after.RenderTransform);
        Assert.All(viewer.SessionsRef, s => Assert.Equal(1, Tab(viewer, s).Opacity));
    });

    [Fact]
    public void ANewTabFadesIn() => With(3, (window, viewer) =>
    {
        PdfViewer.DocumentSession[] before = [.. viewer.SessionsRef];
        // Every value counts, as opening the document can hold up the frames the fade would be seen in.
        List<double> shown = [];
        using (Visual.OpacityProperty.Changed.AddClassHandler<Control>((tab, change) =>
        {
            if (tab.DataContext is PdfViewer.DocumentSession s && !before.Contains(s) && viewer.TabStripCtl.ContainerFromItem(s) == tab) shown.Add(change.GetNewValue<double>());
        }))
        {
            viewer.OpenInNewTabExt(Sample("one more"));
            Wait(1000);
        }
        Assert.Equal(4, viewer.SessionsRef.Count);
        Assert.Equal(0, shown.First());
        Assert.Equal(1, Tab(viewer, viewer.SessionsRef.Last()).Opacity);
    });

    [Fact]
    public void WithoutAnimationsATabIsGoneAtOnce() => With(3, (window, viewer) =>
    {
        Anim.Enabled = false;
        PdfViewer.DocumentSession first = viewer.SessionsRef.First();
        viewer.CloseTabExt(first);
        Assert.DoesNotContain(first, viewer.SessionsRef);
    });

    // Ctrl+W twice in a row closes two tabs, however fast.
    [Fact]
    public void ASecondCloseDuringTheFadeClosesTheNextTab() => With(4, (window, viewer) =>
    {
        viewer.CloseTabExt(viewer.ActiveSessionExt);
        Wait(30);
        viewer.CloseTabExt(viewer.ActiveSessionExt);
        Wait(900);
        Assert.Equal(2, viewer.SessionsRef.Count);
    });

    // The next document is open before the fade, so the closed one can't be edited during it.
    [Fact]
    public void TheNextTabOpensAtOnce() => With(3, (window, viewer) =>
    {
        PdfViewer.DocumentSession[] tabs = [.. viewer.SessionsRef];
        viewer.SwitchToTabExt(tabs[1]);
        Wait(400);
        viewer.CloseTabExt(tabs[1]);
        Assert.Same(tabs[2], viewer.ActiveSessionExt);
        Assert.Contains(tabs[1], viewer.SessionsRef);
        Wait(700);
        Assert.Equal([tabs[0], tabs[2]], viewer.SessionsRef);
    });

    // Opening the file again while its tab fades keeps the tab.
    [Fact]
    public void ATabSomebodyGoesBackToStays() => With(3, (window, viewer) =>
    {
        PdfViewer.DocumentSession open = viewer.ActiveSessionExt!;
        viewer.CloseTabExt(open);
        Assert.Contains(open, viewer.SessionsRef);
        viewer.SwitchToTabExt(open);   // at once: on a slow run a wait here outlasts the fade
        Wait(700);
        Assert.Contains(open, viewer.SessionsRef);
        Assert.Equal(1, Tab(viewer, open).Opacity);
        Assert.True(Tab(viewer, open).IsHitTestVisible);
    });

    // What was changed in it meanwhile was never asked about.
    [Fact]
    public void ATabSomebodyGoesBackToAndLeavesAgainStays() => With(3, (window, viewer) =>
    {
        PdfViewer.DocumentSession open = viewer.ActiveSessionExt!;
        viewer.CloseTabExt(open);
        viewer.SwitchToTabExt(open);
        viewer.SwitchToTabExt(viewer.SessionsRef.First());
        Assert.NotSame(open, viewer.ActiveSessionExt);
        Wait(700);
        Assert.Contains(open, viewer.SessionsRef);
        viewer.CloseTabExt(open);
        Wait(700);
        Assert.DoesNotContain(open, viewer.SessionsRef);
    });

    [Fact]
    public void ClosingEveryTabQuicklyLeavesAnEmptyWindow() => With(2, (window, viewer) =>
    {
        PdfViewer.DocumentSession[] tabs = [.. viewer.SessionsRef];
        viewer.CloseTabExt(viewer.ActiveSessionExt);
        Wait(30);
        viewer.CloseTabExt(viewer.ActiveSessionExt);
        Assert.DoesNotContain(viewer.SessionsRef, tabs.Contains);
        Wait(500);
        Assert.False(Assert.Single(viewer.SessionsRef).HasReadDocument);
    });

    [Fact]
    public void AFadingTabIsTheFirstOneReopened() => With(3, (window, viewer) =>
    {
        string? name = viewer.ActiveSessionExt!.OriginalFile;
        viewer.CloseTabExt(viewer.ActiveSessionExt);
        viewer.ReopenClosedTab();
        Wait(900);
        Assert.Equal(3, viewer.SessionsRef.Count);
        Assert.Equal(name, viewer.ActiveSessionExt!.OriginalFile);
    });

    [Theory]
    [InlineData(Theme.Dark, 1.0, 0, 3)]
    [InlineData(Theme.Dark, 1.25, 1, 3)]
    [InlineData(Theme.SE98, 1.0, 0, 3)]
    [InlineData(Theme.SE98, 1.0, 1, 3)]
    [InlineData(Theme.SE98, 1.25, 1, 0)]
    [InlineData(Theme.SE98, 1.25, 1, 3)]
    [InlineData(Theme.SE98, 1.5, 3, 3)]
    public void AtRestTheStripLooksAsWithoutMotion(Theme theme, double scale, int close, int open)
    {
        uint[]? still = null;
        foreach (bool moving in new[] { false, true })
            With(4, (window, viewer) =>
            {
                window.SetRenderScaling(scale);
                ThemeManager.Apply(theme);
                FilmGrain.Set(false);
                viewer.SwitchToTabExt(viewer.SessionsRef.ElementAt(open));
                Wait(900);
                Anim.Enabled = moving;
                viewer.CloseTabExt(viewer.SessionsRef.ElementAt(close));
                Wait(1500);
                uint[] picture = Pixels(window, viewer.TabBandCtl, scale, $"tabs-{theme}-{scale}-{close}-{open}-{moving}");
                if (still == null) still = picture;
                else Assert.Equal(0, still.Zip(picture).Count(p => p.First != p.Second));
            });
    }

    private static string Sample(string name)
    {
        string file = Path.Combine(Folder, name + ".pdf");
        if (!File.Exists(file)) File.WriteAllBytes(file, new KillerPdf.Engine.Authoring.PdfDocumentBuilder().AddBlankPage(612, 792).Build());
        return file;
    }

    private static Control Tab(PdfViewer viewer, PdfViewer.DocumentSession session) => viewer.TabStripCtl.ContainerFromItem(session)!;

    private static void With(int tabs, Action<Shell.MainWindow, PdfViewer> check) => Run(() =>
    {
        App.SetSetting("RememberChoiceLocked", "1"); App.SetSetting("WhatsNewSeen", "99"); App.SetSetting("AppScale", "1");
        var window = new Shell.MainWindow([.. Enumerable.Range(1, tabs).Select(i => Sample("motion " + i))]) { Width = 1100, Height = 500 };
        try
        {
            window.Show();
            Wait(2500);
            PdfViewer viewer = window.GetVisualDescendants().OfType<PdfViewer>().Single(v => v.Name == "Viewer");
            Assert.Equal(tabs, viewer.SessionsRef.Count);
            check(window, viewer);
        }
        finally
        {
            Anim.Enabled = true;
            ThemeManager.Apply(Theme.Dark);
            window.Close();
        }
    });

    private static uint[] Pixels(TopLevel window, Control band, double scale, string name)
    {
        using WriteableBitmap picture = Assert.IsAssignableFrom<WriteableBitmap>(window.CaptureRenderedFrame());
        if (Environment.GetEnvironmentVariable("KP_LINUX_PNG_DIR") is { Length: > 0 } folder)
            picture.Save(Path.Combine(folder, name + ".png"), PngBitmapEncoderOptions.Default);
        using var pixels = picture.Lock();
        int top = (int)((band.TranslatePoint(new Point(), window)!.Value.Y - 6) * scale), rows = (int)((band.Bounds.Height + 14) * scale);   // the tabs and where they meet the page
        var all = new int[pixels.RowBytes / 4 * rows];
        Marshal.Copy(pixels.Address + top * pixels.RowBytes, all, 0, all.Length);
        return MemoryMarshal.Cast<int, uint>(all).ToArray();
    }
}
