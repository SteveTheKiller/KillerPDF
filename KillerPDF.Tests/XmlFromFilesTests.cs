using System.IO;
using System.Text.RegularExpressions;
using System.Xml;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>XML out of a file is read under a depth limit, so that a small file can't hold the app or end it.</summary>
public sealed class XmlFromFilesTests
{
    [Fact]
    public async Task AWordFileThatNestsWithoutEndIsRefusedAtOnce()
    {
        const int depth = 100_000;
        byte[] file = OfficeConversionTests.Docx(string.Concat(Enumerable.Repeat("<w:p>", depth)) + string.Concat(Enumerable.Repeat("</w:p>", depth)));
        Task work = Task.Run(() => Assert.Throws<XmlException>(() => DocxConverter.Convert(file)));
        Assert.Same(work, await Task.WhenAny(work, Task.Delay(TimeSpan.FromSeconds(5))));
        await work;
    }

    /// <summary>A new reader of file content has to go through the limit as well.</summary>
    [Fact]
    public void EveryXmlTreeFromAFileIsBuiltUnderTheLimit()
    {
        string folder = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(folder, "engine", "KillerPdf.Engine"))) folder = Path.GetDirectoryName(folder)!;
        string[] open = [.. new[] { Path.Combine("engine", "KillerPdf.Engine"), "Features", "Models", "Shell", "Services" }
            .SelectMany(part => Directory.EnumerateFiles(Path.Combine(folder, part), "*.cs", SearchOption.AllDirectories))
            // A print ticket comes from the printer's driver, not from a file.
            .Where(file => Path.GetFileName(file) is not ("BoundedXml.cs" or "PrintJobTicket.cs") && !file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar))
            .Where(file => Regex.IsMatch(File.ReadAllText(file), @"X(Document|Element)\.(Load|Parse)\(|\.LoadXml\(\w+\)|new XPathDocument"))
            .Select(file => Path.GetFileName(file))];
        Assert.Empty(open);
    }
}
