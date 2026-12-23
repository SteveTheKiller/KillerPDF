using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using KillerLauncher;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

// A KillerPDF with no window can't be asked to close through its window, so setup stopped with "still running" and only a
// restart helped. The setup window asks it the way the uninstaller does, which keeps the prompt for unsaved work.
public sealed class RunningCopyCloseTests
{
    private const string CloseRequest = "::KILLERPDF_CLOSE_FOR_UNINSTALL::";

    // Never the real name: that would close the KillerPDF of whoever runs these tests.
    private readonly string _name = "KillerPDF.Test." + Guid.NewGuid().ToString("N");

    /// <summary>A copy of KillerPDF as setup sees it. Time only passes when setup waits.</summary>
    private sealed class Copy : RunningCopyClose.ICopy
    {
        public bool TakesWindowClose;
        public Action<Copy>? OnRequest;
        public Action<Copy>? OnWait;
        public int Requests, Waited;

        public bool HasExited { get; set; }
        public bool HasWindow { get; set; }
        public bool CloseWindow() => HasWindow && TakesWindowClose;
        public void SendCloseRequest() { Requests++; OnRequest?.Invoke(this); }
        public void Wait(int milliseconds) { Waited += milliseconds; OnWait?.Invoke(this); }
    }

    [Fact]
    public void ACopyWithNoWindowIsAskedToClose()
    {
        var copy = new Copy { OnRequest = c => c.HasExited = true };
        Assert.True(RunningCopyClose.Close(copy));
        Assert.Equal(1, copy.Requests);
    }

    [Fact]
    public void ACopyWithNoWindowThatDoesNotAnswerIsGivenUpAfterAFewSeconds()
    {
        var copy = new Copy();
        Assert.False(RunningCopyClose.Close(copy));
        Assert.InRange(copy.Waited, 3_000, 10_000);
        Assert.Equal(1, copy.Requests);
    }

    [Fact]
    public void AnOpenPromptGetsTimeForItsAnswer()
    {
        var copy = new Copy
        {
            OnRequest = c => c.HasWindow = true,
            OnWait = c => c.HasExited = c.Waited >= 40_000,
        };
        Assert.True(RunningCopyClose.Close(copy));
    }

    [Fact]
    public void ACanceledPromptKeepsTheCopyAndStopsSetup()
    {
        var copy = new Copy { OnRequest = c => c.HasWindow = true };
        Assert.False(RunningCopyClose.Close(copy));
        Assert.False(copy.HasExited);
        Assert.InRange(copy.Waited, 55_000, 65_000);
    }

    [Fact]
    public void AnOpenWindowIsClosedAsBefore()
    {
        var copy = new Copy { HasWindow = true, TakesWindowClose = true, OnWait = c => c.HasExited = true };
        Assert.True(RunningCopyClose.Close(copy));
        Assert.Equal(0, copy.Requests);
    }

    [Fact]
    public void AWindowThatOnlyHidesInTheTrayIsAskedToClose()
    {
        var copy = new Copy
        {
            HasWindow = true,
            TakesWindowClose = true,
            OnWait = c => c.HasWindow = false,
            OnRequest = c => c.HasExited = true,
        };
        Assert.True(RunningCopyClose.Close(copy));
        Assert.Equal(1, copy.Requests);
    }

    [Fact]
    public async Task TheRequestReachesTheCurrentApp()
    {
        string account = WindowsIdentity.GetCurrent().User!.Value;
        using Process current = Process.GetCurrentProcess();
        using var server = new SingleInstanceChannel(_name, account, current.SessionId).CreateServer();
        Task<string?> received = Receive(server);
        Assert.True(RunningCopyClose.Send(_name, account, current.Id, current.SessionId));
        Assert.Equal(CloseRequest, await received);
    }

    [Fact]
    public async Task TheRequestReachesVersion184()
    {
        using Process current = Process.GetCurrentProcess();
        using NamedPipeServerStream server = OldServer();
        Task<string?> received = Receive(server);
        Assert.True(RunningCopyClose.Send(_name, WindowsIdentity.GetCurrent().User!.Value, current.Id, current.SessionId));
        Assert.Equal(CloseRequest, await received);
    }

    [Fact]
    public async Task AnotherProcessBehindTheSameNameIsNotAsked()
    {
        using Process current = Process.GetCurrentProcess();
        using NamedPipeServerStream server = OldServer();
        Task<string?> received = Receive(server);
        Assert.False(RunningCopyClose.Send(_name, WindowsIdentity.GetCurrent().User!.Value, current.Id + 1, current.SessionId));
        Assert.Null(await received);
    }

    // The tray's own close only hides the window again, with no prompt.
    [Fact]
    public void TheAppAnswersTheRequestWithARealExit()
    {
        string app = File.ReadAllText(Path.Combine(Root(), "App.xaml.cs"));
        string branch = Between(app, "string.Equals(path, UninstallCloseCommand", "return;");
        Assert.Contains("mw.CloseForSetup", branch, StringComparison.Ordinal);
        string close = Between(File.ReadAllText(Path.Combine(Root(), "Shell", "ExternalOpen.cs")), "void CloseForSetup()", "\n        }");
        Assert.Contains("_tray.Exit();", close, StringComparison.Ordinal);
    }

    // Package managers run setup without its window. What they run stays as it was.
    [Fact]
    public void OnlyTheSetupWindowSendsTheRequest()
    {
        string folder = Path.Combine(Root(), "Packaging", "KillerLauncher");
        Assert.Contains("RunningCopyClose.", File.ReadAllText(Path.Combine(folder, "InstallerWizard.xaml.cs")), StringComparison.Ordinal);
        Assert.DoesNotContain("RunningCopyClose", File.ReadAllText(Path.Combine(folder, "Program.cs")), StringComparison.Ordinal);
    }

    // Its prompt opened behind the setup window, which then seemed to hang for a minute.
    [Fact]
    public void AnOpenWindowComesToTheFrontBeforeItIsClosed()
    {
        string source = File.ReadAllText(Path.Combine(Root(), "Packaging", "KillerLauncher", "RunningCopyClose.cs"));
        string body = source[source.LastIndexOf("public bool CloseWindow()", StringComparison.Ordinal)..];
        int front = body.IndexOf("SetForegroundWindow(", StringComparison.Ordinal);
        Assert.True(front >= 0 && front < body.IndexOf("CloseMainWindow()", StringComparison.Ordinal));
    }

    // A warning about the folder sends an upgrade to the options page, and it stayed there after it had installed.
    [Fact]
    public void AFinishedInstallShowsTheLastPage()
    {
        string wizard = File.ReadAllText(Path.Combine(Root(), "Packaging", "KillerLauncher", "InstallerWizard.xaml.cs"));
        Assert.Matches(@"_installed = true;\s*_page = 2;", wizard);
    }

    // Continue after a failed start left KillerPDF running with no window.
    [Fact]
    public void ACrashBeforeTheFirstWindowOpensOffersOnlyQuit()
    {
        string app = File.ReadAllText(Path.Combine(Root(), "App.xaml.cs"));
        Assert.Matches(@"mainWindow\.Show\(\);\s*_windowOpened = true;", app);
        string queue = Between(app, "private void QueueRecoverableCrashDialog(", "\n        }");
        Assert.Contains("isFatal: !_windowOpened", queue, StringComparison.Ordinal);
        Assert.Contains("if (!_windowOpened) Environment.Exit(1);", queue, StringComparison.Ordinal);
    }

    /// <summary>Version 1.8.4's pipe, whose name carries no account or session.</summary>
    private NamedPipeServerStream OldServer() => new(_name + ".OpenPipe", PipeDirection.In, 1,
        PipeTransmissionMode.Byte, PipeOptions.Asynchronous);

    /// <summary>The line the server gets, or null when the sender leaves without one or never comes.</summary>
    private static async Task<string?> Receive(NamedPipeServerStream server)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            await server.WaitForConnectionAsync(limit.Token);
            using var reader = new StreamReader(server);
            return await reader.ReadLineAsync(limit.Token);
        }
        catch (OperationCanceledException) { return null; }
    }

    private static string Between(string source, string start, string end)
    {
        int from = source.IndexOf(start, StringComparison.Ordinal);
        Assert.True(from >= 0, start + " was not found.");
        int to = source.IndexOf(end, from, StringComparison.Ordinal);
        return source[from..to];
    }

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "KillerPDF.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
