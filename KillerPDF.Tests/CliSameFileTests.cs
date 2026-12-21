using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>
/// 2.0.1: commands refuse an output that is one of their inputs however it is spelled. A second hard link names the same
/// file under another name, so comparing the text of the paths lets the command write over the input it is reading
/// (Features/Cli/PathCase.cs SameFile). It runs the selected fresh app.
/// </summary>
public sealed class CliSameFileTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "killerpdf-cli-same-" + Guid.NewGuid().ToString("N"));

    public CliSameFileTests() => Directory.CreateDirectory(folder);

    public void Dispose()
    {
        try { Directory.Delete(folder, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    [Fact]
    public void MergeRefusesAnOutputThatIsAHardLinkToAnInput()
    {
        byte[] bytes = Pdf();
        string pdf = Write("merge-in.pdf", bytes);
        string link = Link(pdf, "merge-out.pdf");

        var (exit, output) = Run("--merge", link, pdf);

        Assert.True(exit == 2, output);
        Assert.Equal(bytes, File.ReadAllBytes(pdf));
    }

    [Fact]
    public void ExtractPagesRefusesAnOutputThatIsAHardLinkToTheInput()
    {
        byte[] bytes = Pdf();
        string pdf = Write("extract-in.pdf", bytes);
        string link = Link(pdf, "extract-out.pdf");

        var (exit, output) = Run("--extract-pages", pdf, "1", link);

        Assert.True(exit == 2, output);
        Assert.Equal(bytes, File.ReadAllBytes(pdf));
    }

    [Fact]
    public void ExtractPagesStillWritesOverAnotherExistingFile()
    {
        string pdf = Write("extract-source.pdf", Pdf());
        string other = Write("extract-other.pdf", [1, 2, 3]);

        var (exit, output) = Run("--extract-pages", pdf, "1", other);

        Assert.True(exit == 0, output);
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(File.ReadAllBytes(other), 0, 4));
    }

    private string Link(string existing, string name)
    {
        string link = Path.Combine(folder, name);
        Assert.True(CreateHardLink(link, existing, IntPtr.Zero), "CreateHardLink failed");
        return link;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLink(string fileName, string existingFileName, IntPtr securityAttributes);

    private static byte[] Pdf()
    {
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 300] /Resources << >> >>"
        ];
        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new System.Collections.Generic.List<int>();
        for (int index = 0; index < objects.Length; index++)
        {
            offsets.Add(pdf.Length);
            pdf.Append($"{index + 1} 0 obj\n{objects[index]}\nendobj\n");
        }
        int xref = pdf.Length;
        pdf.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (int offset in offsets) pdf.Append($"{offset:D10} 00000 n \n");
        pdf.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    private string Write(string name, byte[] bytes)
    {
        string path = Path.Combine(folder, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private (int ExitCode, string Output) Run(params string[] arguments)
    {
        string exe = Environment.GetEnvironmentVariable("KILLERPDF_CLI_TEST_EXE")
            ?? Path.Combine(RepositoryRoot(), "bin", "Release", "net10.0-windows", "KillerPDF.exe");
        Assert.True(File.Exists(exe), "Build KillerPDF.csproj in Release first: " + exe);
        string expectedVersion = System.Xml.Linq.XDocument.Load(Path.Combine(RepositoryRoot(), "KillerPDF.csproj"))
            .Descendants("FileVersion").Single().Value;
        string? actualVersion = FileVersionInfo.GetVersionInfo(exe).FileVersion;
        Assert.True(actualVersion == expectedVersion,
            $"CLI tests need version {expectedVersion}, but {exe} is {actualVersion}. Build the current app or set KILLERPDF_CLI_TEST_EXE to its fresh payload EXE.");
        var start = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = folder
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
