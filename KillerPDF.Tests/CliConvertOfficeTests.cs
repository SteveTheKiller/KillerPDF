using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>
/// Runs the selected fresh app with convert-office. The command never opens a window; these tests read its exit code
/// and output.
/// </summary>
public sealed class CliConvertOfficeTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "killerpdf-cli-office-" + Guid.NewGuid().ToString("N"));

    public CliConvertOfficeTests() => Directory.CreateDirectory(folder);

    public void Dispose()
    {
        try { Directory.Delete(folder, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    [Fact]
    public void ALetterThePdfIsWithoutIsNamedAfterTheLineNamingTheOutput()
    {
        // U+0378 is not a character, so no font has it.
        string[] lines = Convert("Price\u0378 12");

        Assert.Contains("letter.pdf", lines[0], StringComparison.OrdinalIgnoreCase);
        string warning = Assert.Single(lines[1..]);
        Assert.StartsWith("Warning: No font on this computer has these characters, so the PDF is missing them: ", warning, StringComparison.Ordinal);
        Assert.EndsWith("(U+0378)", warning, StringComparison.Ordinal);
    }

    [Fact]
    public void ADocumentThatIsAllThereSaysNothingMore() => Assert.Single(Convert("Price 12"));

    private string[] Convert(string text)
    {
        string input = Path.Combine(folder, "letter.docx"), pdf = Path.Combine(folder, "letter.pdf");
        File.WriteAllBytes(input, OfficeConversionTests.Docx($"<w:p><w:r><w:t>{text}</w:t></w:r></w:p>"));
        string exe = Environment.GetEnvironmentVariable("KILLERPDF_CLI_TEST_EXE")
            ?? Path.Combine(RepositoryRoot(), "bin", "Release", "net10.0-windows", "KillerPDF.exe");
        Assert.True(File.Exists(exe), "Build KillerPDF.csproj in Release first: " + exe);
        var start = new ProcessStartInfo(exe)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = folder
        };
        foreach (string argument in new[] { "--convert-office", input, pdf }) start.ArgumentList.Add(argument);
        using Process process = Process.Start(start)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync(), error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(120_000))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail("The command did not finish.");
        }
        Assert.True(process.ExitCode == 0, output.Result + error.Result);
        Assert.True(File.Exists(pdf));
        return output.Result.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries);
    }

    private static string RepositoryRoot()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
            if (File.Exists(Path.Combine(folder.FullName, "KillerPDF.csproj"))) return folder.FullName;
        throw new DirectoryNotFoundException("KillerPDF.csproj was not found above the test output.");
    }
}
