using System;
using System.Threading;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

// #582: whoever listens for accessibility events passed for a screen reader, and Windows itself does as soon as a menu, a
// list or a tooltip has opened. A zoom level picked in the footer and then a click or a wheel turn over the page left the
// keyboard on the page's text, where Page Down turned one page of two and the arrows none.
public class ScreenReaderTests
{
    [Fact]
    public void NarratorCountsOnlyWhileItRuns()
    {
        string name = "KillerPDF-test-" + Guid.NewGuid().ToString("N");
        Assert.False(ScreenReader.Holds(name));
        using (new Mutex(false, name)) Assert.True(ScreenReader.Holds(name));
        Assert.False(ScreenReader.Holds(name));
    }

    [Fact]
    public void AListeningProgramIsNoScreenReader()
    {
        string focus = ShellSource.Between(ShellSource.Read("Controls", "Viewer", "PdfViewer.Api.cs"),
            "private void FocusDocumentView()", "internal void PageListSelectionChangedExt");
        Assert.Contains("ScreenReader.IsRunning", focus, StringComparison.Ordinal);
        Assert.DoesNotContain("ListenerExists", focus, StringComparison.Ordinal);
    }

    // A screen reader can start or stop while the keyboard is on the page, and the next click goes by that.
    [Fact]
    public void AClickAsksAgainWhileThePageHasTheKeyboard()
    {
        string click = ShellSource.Between(ShellSource.Read("Controls", "Viewer", "PdfViewer.Api.cs"),
            "internal void FocusReadingSurfaceExt()", "private void FocusDocumentView()");
        Assert.Contains("IsKeyboardFocusWithin && !onPage) return;", click, StringComparison.Ordinal);
    }
}
