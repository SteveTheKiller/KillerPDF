using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using KillerPDF.Features;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Security;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>A PDF that needs a password never prints its encrypted bytes as if they were text. Every command
/// that reads one stops with a message, and goes ahead when it is given the password.</summary>
public sealed class CliLockedInputTests : IDisposable
{
    private const string Reader = "reader", Title = "TITLEMARKER", Word = "WORDMARKER";
    private readonly string folder = Path.Combine(Path.GetTempPath(), "killerpdf-cli-locked-" + Guid.NewGuid().ToString("N"));

    public CliLockedInputTests() => Directory.CreateDirectory(folder);

    public void Dispose()
    {
        try { Directory.Delete(folder, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    [Theory]
    [InlineData("--document-info")]
    [InlineData("--search-text", Word)]
    [InlineData("--accessibility")]
    [InlineData("--print-production")]
    [InlineData("--signatures")]
    [InlineData("--layers")]
    [InlineData("--portfolio")]
    [InlineData("--navigation-audit")]
    [InlineData("--separations")]
    [InlineData("--preflight")]
    [InlineData("--attachments")]
    [InlineData("--comments")]
    [InlineData("--measurements")]
    [InlineData("--recognize-fields")]
    [InlineData("--compare-structure", "IN")]
    public void AReportStopsWithoutThePasswordAndRunsWithIt(string command, params string[] more)
    {
        string input = Locked();
        string[] rest = [.. more.Select(value => value == "IN" ? input : value)];

        var (exit, output) = Run([command, input, .. rest]);
        Assert.True(exit == 1, $"{exit}: {output}");
        Assert.Contains("password", output);

        (exit, output) = Run([command, input, .. rest, "--password", "wrong"]);
        Assert.True(exit == 1, $"{exit}: {output}");
        Assert.Contains("password", output);

        (exit, output) = Run([command, input, .. rest, "--password", Reader]);
        Assert.True(exit is 0 or 3, $"{exit}: {output}");
        Assert.DoesNotContain("password", output);
    }

    [Fact]
    public void ThePasswordShowsTheRealValues()
    {
        string input = Locked();

        Assert.Contains(Title, Run(["--document-info", input, "--password", Reader]).Output);
        Assert.Contains("\"totalHits\":1", Run(["--search-text", input, Word, "--password", Reader]).Output);
    }

    [Theory]
    [InlineData("--redact")]
    [InlineData("--auto-bookmarks")]
    [InlineData("--set-metadata")]
    [InlineData("--rotate-pages")]
    [InlineData("--toc")]
    [InlineData("--recognize-fields")]
    public void AnEditOfALockedFileSaysToDecryptItFirst(string command) =>
        Assert.Equal(CliProtectionGate.EncryptedInputMessage, CliProtectionGate.VerbRefusal(command,
            [Locked(), Path.Combine(folder, "out.pdf")], new Dictionary<string, string>()));

    private string Locked()
    {
        var words = new PdfContentStreamBuilder().BeginText().SetFont(PdfStandardFont.Helvetica, 12).MoveText(20, 100)
            .ShowLatin1Text(Word).EndText();
        string path = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".pdf");
        File.WriteAllBytes(path, new PdfDocumentBuilder().AddPage(200, 200, words)
            .SetMetadata(new PdfDocumentMetadata { Title = Title })
            .SetPasswordEncryption(new PdfPasswordEncryptionOptions { UserPassword = Reader, OwnerPassword = "owner" })
            .Build());
        return path;
    }

    private (int ExitCode, string Output) Run(string[] arguments)
    {
        string exe = Environment.GetEnvironmentVariable("KILLERPDF_CLI_TEST_EXE")
            ?? Path.Combine(RepositoryRoot(), "bin", "Release", "net10.0-windows", "KillerPDF.exe");
        Assert.True(File.Exists(exe), "Build KillerPDF.csproj in Release first: " + exe);
        var start = new ProcessStartInfo(exe)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = folder
        };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        using Process process = Process.Start(start)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync(), error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(120_000))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail("The command did not finish.");
        }
        return (process.ExitCode, output.Result + error.Result);
    }

    private static string RepositoryRoot()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "KillerPDF.csproj")))
            root = Path.GetDirectoryName(root) ?? throw new DirectoryNotFoundException("KillerPDF.csproj");
        return root;
    }
}
