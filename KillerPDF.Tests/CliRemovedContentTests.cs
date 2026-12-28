using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;
using KillerPdf.Engine.Signing;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>What a command takes out is not in the file it writes. A signed file keeps it, and the command says so.</summary>
public sealed class CliRemovedContentTests : IDisposable
{
    private const string Old = "GONEMARKER";
    private const string Warning = "is still inside the file";
    private readonly string folder = Path.Combine(Path.GetTempPath(), "killerpdf-cli-removed-" + Guid.NewGuid().ToString("N"));

    public CliRemovedContentTests() => Directory.CreateDirectory(folder);

    public void Dispose()
    {
        try { Directory.Delete(folder, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    [Theory]
    [InlineData("--delete-comments")]
    [InlineData("--delete-pages")]
    [InlineData("--import-form-data")]
    [InlineData("--flatten-forms")]
    [InlineData("--set-metadata")]
    public void TheWrittenFileNoLongerHoldsIt(string command)
    {
        byte[] source = Source(command);
        Assert.True(RemovedContentTests.Holds(source, Old));

        var (exit, output, saved) = Run(command, source);

        Assert.True(exit == 0, output);
        Assert.False(RemovedContentTests.Holds(saved, Old), output);
        Assert.DoesNotContain(Warning, output);
    }

    [Fact]
    public void ASignedFileKeepsItAndTheCommandSaysSo()
    {
        byte[] signed = PdfDetachedSignatureWriter.Sign(PdfDocument.Open(Source("--delete-comments")),
            _ => [0x30, 0x00], new PdfSignatureOptions { ReservedSignatureSize = 16 });

        var (exit, output, saved) = Run("--delete-comments", signed);

        Assert.True(exit == 0, output);
        Assert.True(saved.AsSpan(0, signed.Length).SequenceEqual(signed));
        Assert.Contains(Warning, output);
    }

    private static byte[] Source(string command)
    {
        var words = new PdfContentStreamBuilder().BeginText().SetFont(PdfStandardFont.Helvetica, 12).MoveText(20, 100)
            .ShowLatin1Text(command == "--delete-pages" ? Old : "kept").EndText();
        byte[] plain = new PdfDocumentBuilder().AddBlankPage().AddPage(200, 200, words)
            .SetMetadata(new PdfDocumentMetadata { Title = command == "--set-metadata" ? Old : "kept" }).Build();
        PdfDocument document = PdfDocument.Open(plain);
        return command switch
        {
            "--delete-comments" => new PdfIncrementalAnnotationEditor(document).AddTextNote(0, 50, 50, Old).Build(),
            "--delete-pages" => new PdfIncrementalPageEditor(document).AddBookmark("To it", 1).Build(),
            "--import-form-data" => new PdfIncrementalPageEditor(document).AddTextField(0, "f", 20, 20, 100, 20, Old, defaultValue: "").Build(),
            "--flatten-forms" => new PdfIncrementalPageEditor(document).AddTextField(0, "f", 20, 20, 100, 20, "shown",
                fieldMetadata: new PdfFormFieldMetadata { Tooltip = Old }).Build(),
            _ => plain
        };
    }

    private (int ExitCode, string Output, byte[] Saved) Run(string command, byte[] source)
    {
        string input = Path.Combine(folder, "in.pdf"), saved = Path.Combine(folder, "out.pdf"), data = Path.Combine(folder, "data.fdf");
        File.WriteAllBytes(input, source);
        File.WriteAllBytes(data, PdfFdfFormData.Write(new PdfFormDataSet { Fields = [new PdfFormDataField { Name = "f", Values = ["new"] }] }));
        string[] arguments = command switch
        {
            "--delete-pages" => [command, input, "2", saved],
            "--import-form-data" => [command, input, data, saved],
            "--set-metadata" => [command, input, saved, "--title", "new"],
            _ => [command, input, saved]
        };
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
        string text = output.Result + error.Result;
        Assert.True(File.Exists(saved), text);
        return (process.ExitCode, text, File.ReadAllBytes(saved));
    }

    private static string RepositoryRoot()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "KillerPDF.csproj")))
            root = Path.GetDirectoryName(root) ?? throw new DirectoryNotFoundException("KillerPDF.csproj");
        return root;
    }
}
