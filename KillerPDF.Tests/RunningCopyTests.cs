using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using KillerFamily.Deployment;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

// Issue 587: a KillerPDF without a window took every file later launches sent it and opened none of them.
public sealed class RunningCopyTests
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(400), Long = TimeSpan.FromSeconds(20);

    /// <summary>One place for a running copy, as a launch sees it.</summary>
    private sealed class Place(Func<int, HandoffAnswer> answer, Func<int, bool>? free = null) : ICopyPlace
    {
        public readonly List<string> Taken = [];
        public int Asked, Tries;
        public bool Claimed;
        public bool IsHeld => !Claimed && !(free?.Invoke(0) ?? false);
        public bool TryClaim() => Claimed = free?.Invoke(++Tries) ?? false;
        public HandoffAnswer Send(string message)
        {
            HandoffAnswer said = answer(++Asked);
            if (said == HandoffAnswer.Taken) Taken.Add(message);
            return said;
        }
    }

    private static Place Free() => new(_ => HandoffAnswer.None, _ => true);
    private static CopyStart Start(string[] messages, params Place[] places) => RunningCopy.Start(places, messages, Short, _ => { });

    [Fact]
    public void TheFirstLaunchIsTheRunningCopy()
        => Assert.Equal(new CopyStart(CopyRole.First, 0, 0), Start(["a"], Free(), Free()));

    [Fact]
    public void ALaterLaunchHandsItsFilesOver()
    {
        var running = new Place(_ => HandoffAnswer.Taken);
        Assert.Equal(CopyRole.HandedOver, Start(["a", "b"], running, Free()).Role);
        Assert.Equal(["a", "b"], running.Taken);
    }

    [Fact]
    public void ACopyThatNeverAnswersDoesNotStopTheNextOneFromOpening()
    {
        var stuck = new Place(_ => HandoffAnswer.None);
        var second = Free();
        Assert.Equal(new CopyStart(CopyRole.Alongside, 1, 0), Start(["a"], stuck, second));
        Assert.True(second.Claimed);
    }

    // Without this every file opened while the first copy is stuck waits for it again and gets one more window.
    [Fact]
    public void TheNextFileGoesToTheCopyThatOpenedBesideTheStuckOneWithoutAskingTheStuckOne()
    {
        var stuck = new Place(_ => HandoffAnswer.None);
        var second = new Place(_ => HandoffAnswer.Taken);
        Assert.Equal(CopyRole.HandedOver, Start(["a"], stuck, second).Role);
        Assert.Equal(0, stuck.Asked);
    }

    [Fact]
    public void ALaunchWhileTheOldCopyIsClosingTakesItsPlace()
    {
        var closing = new Place(_ => HandoffAnswer.Leaving, tries => tries >= 3);
        Assert.Equal(new CopyStart(CopyRole.First, 0, 0), Start(["a"], closing, Free()));
    }

    [Fact]
    public void FilesTheOldCopyTookBeforeItStoppedAreNotOpenedTwice()
    {
        var stuck = new Place(asked => asked <= 2 ? HandoffAnswer.Taken : HandoffAnswer.None);
        Assert.Equal(new CopyStart(CopyRole.Alongside, 1, 2), Start(["a", "b", "c"], stuck, Free()));
    }

    [Fact]
    public void WithEveryPlaceStuckTheFileStillOpens()
    {
        static Place Stuck() => new(_ => HandoffAnswer.None);
        Assert.Equal(new CopyStart(CopyRole.Alongside, -1, 0), Start(["a"], Stuck(), Stuck()));
    }

    [Fact]
    public void AMessageIsTakenOnlyOnceAWindowHasIt()
    {
        Assert.True(Handoff.Ask(run => run(), () => true, Long));
        Assert.False(Handoff.Ask(run => run(), () => false, Long));
    }

    // The launch that gave up has opened the file itself by then.
    [Fact]
    public void AWindowThatWakesUpTooLateDoesNotOpenTheFileAsWell()
    {
        Action? later = null;
        bool opened = false;
        Assert.Null(Handoff.Ask(run => later = run, () => opened = true, TimeSpan.FromMilliseconds(50)));
        later!();
        Assert.False(opened);
    }

    [Fact]
    public void AFileThatIsStillBeingOpenedIsInHand()
        => Assert.True(Handoff.Ask(run => new Thread(() => run()) { IsBackground = true }.Start(),
            () => { Thread.Sleep(1500); return false; }, TimeSpan.FromMilliseconds(500)));

    private static SingleInstanceChannel Channel() => new("KillerPDF.Test." + Guid.NewGuid().ToString("N"),
        WindowsIdentity.GetCurrent().User!.Value, 0);

    private static Thread Serve(NamedPipeServerStream server, bool? answer, Action<string?>? read = null)
    {
        var thread = new Thread(() =>
        {
            using (server)
            {
                server.WaitForConnection();
                string text = SingleInstanceChannel.ReadMessage(server, 1024, Long)!;
                SingleInstanceChannel.Wanted(server, ref text);
                read?.Invoke(text);
                SingleInstanceChannel.Reply(server, answer);
            }
        }) { IsBackground = true };
        thread.Start();
        return thread;
    }

    [Theory]
    [InlineData(true, HandoffAnswer.Taken)]
    [InlineData(false, HandoffAnswer.Leaving)]
    [InlineData(null, HandoffAnswer.None)]
    public void TheLaunchHearsWhatTheRunningCopySays(bool? said, object heard)
    {
        var channel = Channel();
        string? got = null;
        Thread server = Serve(channel.CreateServer(), said, text => got = text);
        Assert.Equal(heard, channel.Send("C:\\a.pdf", Long, Long));
        Assert.True(server.Join(Long));
        Assert.Equal("C:\\a.pdf", got);
    }

    [Fact]
    public void ACopyThatTakesTheConnectionAndNeverReadsIsGivenUp()
    {
        var channel = Channel();
        using var server = channel.CreateServer();
        var clock = Stopwatch.StartNew();
        Assert.Equal(HandoffAnswer.None, channel.Send(new string('a', 20_000), Long, Short));
        Assert.InRange(clock.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void ACopyWithNoPipeIsGivenUp()
        => Assert.Equal(HandoffAnswer.None, Channel().Send("C:\\a.pdf", Short, Short));

    // The whole copy was frozen, so not even its pipe's thread noticed that the launch had given up.
    [Fact]
    public void ACopyThatWakesUpAfterTheLaunchGaveUpDoesNotOpenTheFileAsWell()
    {
        var channel = Channel();
        using var gaveUp = new ManualResetEventSlim();
        bool wantedAtFirst = false, wantedLater = true;
        using var server = channel.CreateServer();
        var frozen = new Thread(() =>
        {
            server.WaitForConnection();
            string text = SingleInstanceChannel.ReadMessage(server, 1024, Long)!;
            Func<bool> wanted = SingleInstanceChannel.Wanted(server, ref text);
            wantedAtFirst = wanted();
            gaveUp.Wait(Long);
            wantedLater = wanted();
        }) { IsBackground = true };
        frozen.Start();
        Assert.Equal(HandoffAnswer.None, channel.Send("C:\\a.pdf", Long, Short));
        gaveUp.Set();
        Assert.True(frozen.Join(Long));
        Assert.True(wantedAtFirst);
        Assert.False(wantedLater);
    }

    // They don't wait for an answer, so leaving at once doesn't mean that they gave up.
    [Fact]
    public void AnOlderLaunchIsServedAfterItHasLeft()
    {
        var channel = Channel();
        bool wanted = false;
        using var server = channel.CreateServer();
        var running = new Thread(() =>
        {
            server.WaitForConnection();
            string text = SingleInstanceChannel.ReadMessage(server, 1024, Long)!;
            Thread.Sleep(300);
            wanted = SingleInstanceChannel.Wanted(server, ref text)();
        }) { IsBackground = true };
        running.Start();
        Assert.True(channel.TrySend("C:\\a.pdf"));
        Assert.True(running.Join(Long));
        Assert.True(wanted);
    }

    // 2.0.1's pipe only reads. An answer can't be had from it, so its copy counts as having the file, as before.
    [Fact]
    public void AnOlderRunningCopyStillGetsTheFile()
    {
        var channel = Channel();
        string? got = null;
        using var server = new NamedPipeServerStream(channel.PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        var reader = new Thread(() => { server.WaitForConnection(); got = SingleInstanceChannel.ReadMessage(server, 1024, Long); }) { IsBackground = true };
        reader.Start();
        Assert.Equal(HandoffAnswer.Taken, channel.Send("C:\\a.pdf", Long, Long));
        Assert.True(reader.Join(Long));
        Assert.Equal("C:\\a.pdf", got);
    }

    // Setup, and 2.0.1's own launches, write their line and leave.
    [Fact]
    public void ASenderThatLeavesWithoutTheAnswerDoesNotHoldTheRunningCopy()
    {
        var channel = Channel();
        string? got = null;
        Thread server = Serve(channel.CreateServer(), true, text => got = text);
        Assert.True(channel.TrySend("C:\\a.pdf"));
        Assert.True(server.Join(Long));
        Assert.Equal("C:\\a.pdf", got);
    }

    [Fact]
    public void APlaceIsFreeAgainWhenItsCopyHasEnded()
    {
        var channel = Channel();
        using var first = new InstancePlace(channel);
        Assert.True(first.TryClaim());
        bool second = true, held = false, third = false;
        void On(Action work) { var t = new Thread(() => work()); t.Start(); t.Join(); }
        On(() => { using var other = new InstancePlace(channel); held = other.IsHeld; second = other.TryClaim(); });
        first.Dispose();
        On(() => { using var other = new InstancePlace(channel); third = other.TryClaim(); });
        Assert.True(held);
        Assert.False(second);
        Assert.True(third);
    }

    private static string Source(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "KillerPDF.sln"))) dir = dir.Parent;
        return File.ReadAllText(Path.Combine([dir!.FullName, .. parts]));
    }

    // The stuck copy may hold the only record of what was open, and it may wake up and write its own.
    [Fact]
    public void ACopyBesideAStuckOneLeavesTheStoredSessionAlone()
    {
        Assert.Contains("SessionWritesHeld => Alongside ||", Source("App.SessionStore.cs"), StringComparison.Ordinal);
        Assert.Matches(@"private void RestoreLastSession\(string\[\] args\)\s*\{\s*if \(App\.Alongside\)", Source("Shell", "SessionRestore.cs"));
        Assert.Contains("App.Alongside || rememberFiles && keepStoredSession", Source("Shell", "MainWindow.xaml.cs"), StringComparison.Ordinal);
    }
}
