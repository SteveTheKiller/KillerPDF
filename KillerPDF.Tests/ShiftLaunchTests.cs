using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

// #513: Shift+Enter on PDFs selected in File Explorer opens them together in a new window. Explorer
// starts one launch per file and says nothing about Shift, so each launch reads Shift itself and
// marks the path it forwards to the running window.
public sealed class ShiftLaunchTests
{
    [Fact]
    public void AMarkedPathComesBackWhole()
    {
        string message = ShiftLaunch.Mark(@"C:\Data\My book.pdf");
        Assert.True(ShiftLaunch.TryUnmark(message, out string path));
        Assert.Equal(@"C:\Data\My book.pdf", path);
    }

    [Fact]
    public void APlainPathIsNotANewWindowLaunch()
    {
        Assert.False(ShiftLaunch.TryUnmark(@"C:\Data\book.pdf", out _));
    }

    [Fact]
    public void AMarkerWithoutAPathIsIgnored()
    {
        Assert.False(ShiftLaunch.TryUnmark(ShiftLaunch.Mark(""), out _));
    }

    // With KillerPDF closed, the first launch of the selection becomes the window and the rest
    // join it, so one Shift+Enter never makes two windows.
    [Theory]
    [InlineData(false, 1.0, true)]
    [InlineData(false, 60.0, true)]
    [InlineData(true, 1.0, false)]
    [InlineData(true, 60.0, true)]
    public void ShiftLaunchesJoinAWindowTheSameSelectionJustStarted(bool primaryStartedWithShift, double secondsSinceStart, bool expected)
    {
        Assert.Equal(expected, ShiftLaunch.OpensNewWindow(primaryStartedWithShift, TimeSpan.FromSeconds(secondsSinceStart)));
    }

    // BF-A05: a Shift launch of file.pdf#page=7 or file.pdf --page 7 opens the new window at that page.
    private const string Book = @"C:\Data\book.pdf";
    private static bool OnDisk(string path) => path == Book;

    [Fact]
    public void AShiftLaunchKeepsItsPage()
    {
        string? message = ShiftLaunch.ForwardMessage(new LaunchTarget(Book, 7), shiftHeld: true, OnDisk, path => path);

        Assert.True(ShiftLaunch.TryUnmark(message!, out string marked));
        Assert.True(ShiftLaunch.NamesFile(marked, OnDisk));
        Assert.Equal(new LaunchTarget(Book, 7), LaunchTarget.FromText(marked, OnDisk));
    }

    [Fact]
    public void AShiftLaunchForwardsTheFullPath()
    {
        string? message = ShiftLaunch.ForwardMessage(new LaunchTarget("book.pdf", 3), shiftHeld: true,
            path => path is "book.pdf" or Book, path => @"C:\Data\" + path);

        Assert.True(ShiftLaunch.TryUnmark(message!, out string marked));
        Assert.Equal(new LaunchTarget(Book, 3), LaunchTarget.FromText(marked, OnDisk));
    }

    [Fact]
    public void APlainLaunchStillCarriesItsPageUnmarked()
    {
        string? message = ShiftLaunch.ForwardMessage(new LaunchTarget(Book, 7), shiftHeld: false, OnDisk, path => path);

        Assert.False(ShiftLaunch.TryUnmark(message!, out _));
        Assert.Equal(new LaunchTarget(Book, 7), LaunchTarget.FromText(message!, OnDisk));
    }

    [Fact]
    public void AMissingFileIsNeverMarked()
    {
        string? message = ShiftLaunch.ForwardMessage(new LaunchTarget(@"C:\Data\gone.pdf", null), shiftHeld: true, OnDisk, path => path);

        Assert.Equal(@"C:\Data\gone.pdf", message);
        Assert.Null(ShiftLaunch.ForwardMessage(null, shiftHeld: true, OnDisk, path => path));
        Assert.False(ShiftLaunch.NamesFile(@"C:\Data\gone.pdf#page=2", OnDisk));
    }

    [Fact]
    public void ShiftIsReadBeforeAnythingElseAtStartup()
    {
        // Before WPF loads: App is a WPF type, so Main names it only in the method it calls afterward.
        Assert.Contains("<StartupObject>KillerPDF.Program</StartupObject>", ShellSource.Read("KillerPDF.csproj"));
        string main = ShellSource.Between(ShellSource.Read("Program.cs"), "private static void Main()", "[MethodImpl");
        Assert.Contains("StartedWithShift = Services.ShiftLaunch.ShiftHeld();", main);
        Assert.DoesNotContain("App.", main);
        string app = ShellSource.Read("App.xaml.cs");
        string startup = ShellSource.Between(app, "protected override void OnStartup(", "if (e.Args.Length > 0");
        Assert.Contains("StartedWithShift = Program.StartedWithShift;", startup);
        string secondary = ShellSource.Between(app, "private static string[] LaunchMessages(", "private bool ClaimPlace(");
        Assert.Contains("ShiftLaunch.Mark(", secondary);
    }
}
