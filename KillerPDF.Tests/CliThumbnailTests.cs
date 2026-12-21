using System;
using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>
/// 2.0.1: thumbnail draws a file's first page as a PNG no bigger than a square, for the Linux file managers'
/// thumbnailer entry (Linux/Thumbnailer). It runs the selected fresh app and reads the PNG it writes.
/// </summary>
public sealed class CliThumbnailTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "killerpdf-cli-thumb-" + Guid.NewGuid().ToString("N"));

    public CliThumbnailTests() => Directory.CreateDirectory(folder);

    public void Dispose()
    {
        try { Directory.Delete(folder, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    [Fact]
    public void APdfsFirstPageFitsTheSizeAsked()
    {
        // The page is 200 by 300 points, so at 128 its height is 128 and its width 85.
        string pdf = Write("page.pdf", Pdf(200, 300));
        string png = Path.Combine(folder, "page.png");

        var (exit, output) = Run("--thumbnail", pdf, png, "--size", "128");

        Assert.True(exit == 0, output);
        var (width, height) = PngSize(png);
        Assert.Equal(128, height);
        Assert.InRange(width, 85, 86);
    }

    [Fact]
    public void APdfWhoseNameDoesNotSaySoIsKnownByItsFirstBytes()
    {
        // The file manager picks the thumbnailer by what the file is, as a download saved with no extension is.
        string pdf = Write("download", Pdf(200, 300));
        string png = Path.Combine(folder, "download.png");

        var (exit, output) = Run("--thumbnail", pdf, png, "--size", "128");

        Assert.True(exit == 0, output);
        Assert.Equal(128, PngSize(png).Height);
    }

    [Fact]
    public void TheSizeIs256WhenNoneIsGiven()
    {
        string pdf = Write("wide.pdf", Pdf(400, 100));
        string png = Path.Combine(folder, "wide.png");

        var (exit, output) = Run("--thumbnail", pdf, png);

        Assert.True(exit == 0, output);
        Assert.Equal((256, 64), PngSize(png));
    }

    [Fact]
    public void AnEpubGetsItsFirstPage()
    {
        string book = Write("book.epub", NativeDiagnosticsTests.Book("<p>One</p>", "<p>Two</p>"));
        string png = Path.Combine(folder, "book.png");

        var (exit, output) = Run("--thumbnail", book, png, "--size", "128");

        Assert.True(exit == 0, output);
        var (width, height) = PngSize(png);
        Assert.Equal(128, Math.Max(width, height));
    }

    [Fact]
    public void ADjvuBookGetsItsFirstPage()
    {
        string book = Write("book.djvu", NativeWorkingDocumentTests.DjvuPage());
        string png = Path.Combine(folder, "book.png");

        var (exit, output) = Run("--thumbnail", book, png, "--size", "64");

        Assert.True(exit == 0, output);
        var (width, height) = PngSize(png);
        Assert.True(Math.Max(width, height) <= 64 && width > 0 && height > 0, $"{width}x{height}");
    }

    [Fact]
    public void AnExistingThumbnailIsReplaced()
    {
        // The desktop names the output and expects it written, even where a stale one is.
        string pdf = Write("page.pdf", Pdf(200, 300));
        string png = Write("old.png", [1, 2, 3]);

        var (exit, output) = Run("--thumbnail", pdf, png, "--size", "32");

        Assert.True(exit == 0, output);
        Assert.Equal(32, PngSize(png).Height);
    }

    [Theory]
    [InlineData("notes.txt")]
    [InlineData("missing.pdf")]
    public void AFileItCannotDrawIsBadUsageAndWritesNothing(string name)
    {
        string input = name == "notes.txt" ? Write(name, "text"u8.ToArray()) : Path.Combine(folder, name);
        string png = Path.Combine(folder, "out.png");

        var (exit, _) = Run("--thumbnail", input, png);

        Assert.Equal(2, exit);
        Assert.False(File.Exists(png));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("5000")]
    [InlineData("big")]
    public void ASizeOutsideOneTo2048IsBadUsage(string size)
    {
        string pdf = Write("page.pdf", Pdf(200, 300));

        Assert.Equal(2, Run("--thumbnail", pdf, Path.Combine(folder, "out.png"), "--size", size).ExitCode);
    }

    [Fact]
    public void AnOutputThatIsTheInputIsBadUsageAndLeavesTheFile()
    {
        byte[] bytes = Pdf(200, 300);
        string pdf = Write("same.pdf", bytes);

        var (exit, output) = Run("--thumbnail", pdf, pdf);

        Assert.True(exit == 2, output);
        Assert.Equal(bytes, File.ReadAllBytes(pdf));
    }

    [Fact]
    public void AnOutputThatNamesTheInputAnotherWayIsBadUsageAndLeavesTheFile()
    {
        byte[] bytes = Pdf(200, 300);
        string pdf = Write("other-name.pdf", bytes);

        // The same file, spelled with the long-path prefix, which a full path keeps.
        var (exit, output) = Run("--thumbnail", pdf, @"\\?\" + pdf);

        Assert.True(exit == 2, output);
        Assert.Equal(bytes, File.ReadAllBytes(pdf));
    }

    [Fact]
    public void AHardLinkToTheInputIsBadUsageAndLeavesTheFile()
    {
        byte[] bytes = Pdf(200, 300);
        string pdf = Write("linked.pdf", bytes);
        string link = Path.Combine(Path.GetDirectoryName(pdf)!, "linked-too.png");
        Assert.True(CreateHardLink(link, pdf, IntPtr.Zero), "CreateHardLink failed");

        var (exit, output) = Run("--thumbnail", pdf, link);

        Assert.True(exit == 2, output);
        Assert.Equal(bytes, File.ReadAllBytes(pdf));
    }

    [Fact]
    public void AnExistingOtherFileIsWrittenOver()
    {
        string pdf = Write("source.pdf", Pdf(200, 300));
        string png = Write("existing.png", [1, 2, 3]);

        var (exit, output) = Run("--thumbnail", pdf, png);

        Assert.True(exit == 0, output);
        Assert.True(PngSize(png).Width > 0, "the other file was not replaced by a thumbnail");
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLink(string fileName, string existingFileName, IntPtr securityAttributes);

    private static (int Width, int Height) PngSize(string png)
    {
        byte[] bytes = File.ReadAllBytes(png);
        Assert.True(bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }), "not a PNG");
        return (BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20)));
    }

    private static byte[] Pdf(int width, int height)
    {
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {width} {height}] /Resources << >> >>"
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
