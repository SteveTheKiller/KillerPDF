using KillerFamily.Deployment;
using Xunit;

namespace KillerPDF.Tests;

// Issue 587: KillerPDF stayed in the background for two days after its last window had closed.
public sealed class ExitGuardTests
{
    private static readonly TimeSpan Soon = TimeSpan.FromMilliseconds(100), Long = TimeSpan.FromSeconds(20);

    private sealed class App
    {
        public readonly ManualResetEventSlim Ended = new(), Logged = new();
        public readonly List<string> Log = [];
        public Func<ExitGuard.WindowsLeft>? Windows = () => new([], false);
        public readonly ExitGuard Guard;

        public App(TimeSpan? longWork = null) => Guard = new("TestApp", line => { lock (Log) Log.Add(line); Logged.Set(); }, () => Ended.Set(),
            // A window thread that never gets to it is one that is stuck.
            run => { if (Windows != null) run(); }, () => Windows!(), Soon, longWork ?? Long);

        public string Line { get { lock (Log) return Assert.Single(Log); } }
    }

    [Fact]
    public void AShutdownThatHangsIsLoggedAndEnded()
    {
        var app = new App();
        app.Guard.Reached("deleting temporary files");
        app.Guard.Arm();
        Assert.True(app.Ended.Wait(Long));
        Assert.Contains("deleting temporary files", app.Line, StringComparison.Ordinal);
        Assert.DoesNotContain("\n", app.Line, StringComparison.Ordinal);
    }

    [Fact]
    public void TheLogNamesTheWindowThatKeptTheAppRunning()
    {
        var app = new App { Windows = () => new(["LostDialog"], false) };
        app.Guard.Arm();
        Assert.True(app.Ended.Wait(Long));
        Assert.Contains("LostDialog", app.Line, StringComparison.Ordinal);
    }

    [Fact]
    public void TheLogNamesAThreadByItsName()
    {
        using var stop = new ManualResetEventSlim();
        var thread = new Thread(() => stop.Wait()) { IsBackground = true, Name = "KillerPDF named thread" };
        thread.Start();
        var app = new App();
        app.Guard.Arm();
        Assert.True(app.Ended.Wait(Long));
        stop.Set();
        Assert.Contains("KillerPDF named thread", app.Line, StringComparison.Ordinal);
    }

    [Fact]
    public void AStuckWindowThreadIsLoggedAndEnded()
    {
        var app = new App { Windows = null };
        app.Guard.Arm();
        Assert.True(app.Ended.Wait(Long));
        Assert.Contains("window thread doesn't answer", app.Line, StringComparison.Ordinal);
    }

    [Fact]
    public void AnOpenDialogKeepsTheAppRunning()
    {
        var app = new App { Windows = () => new(["CrashDialog"], true) };
        app.Guard.Arm();
        Assert.False(app.Ended.Wait(TimeSpan.FromSeconds(1)));
        app.Windows = () => new([], false);
        Assert.True(app.Ended.Wait(Long));
    }

    [Fact]
    public void ANewWindowStopsTheGuard()
    {
        var app = new App();
        app.Guard.Arm();
        app.Guard.Disarm();
        Assert.False(app.Ended.Wait(TimeSpan.FromSeconds(1)));
        Assert.Empty(app.Log);
    }

    [Fact]
    public void WorkInProgressIsLeftToFinish()
    {
        var app = new App();
        IDisposable printing = app.Guard.Hold("printing");
        app.Guard.Arm();
        Assert.False(app.Ended.Wait(TimeSpan.FromSeconds(1)));
        printing.Dispose();
        Assert.True(app.Ended.Wait(Long));
    }

    // A print job the spooler never answers may be what held it, so that has to reach the log too.
    [Fact]
    public void WorkThatNeverFinishesIsLoggedAndNotEnded()
    {
        var app = new App(longWork: Soon);
        using IDisposable printing = app.Guard.Hold("printing");
        app.Guard.Arm();
        Assert.True(app.Logged.Wait(Long));
        Assert.False(app.Ended.Wait(TimeSpan.FromSeconds(1)));
        Assert.Contains("printing", app.Line, StringComparison.Ordinal);
        app.Guard.Disarm();
    }

    [Fact]
    public void ALogThatCannotBeWrittenStillEndsTheApp()
    {
        using var ended = new ManualResetEventSlim();
        var guard = new ExitGuard("TestApp", _ => throw new System.IO.IOException(), ended.Set, run => run(), () => new([], false), Soon, Long);
        guard.Arm();
        Assert.True(ended.Wait(Long));
    }
}
