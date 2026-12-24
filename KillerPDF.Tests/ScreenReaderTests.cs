using System;
using System.Threading;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

// #582: a program that listens for accessibility events passed for a screen reader, so a click on the page left the
// keyboard on the page's text, where the arrows turn no page.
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
