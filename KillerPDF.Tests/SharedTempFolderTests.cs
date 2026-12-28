using System.IO;
using System.Text.RegularExpressions;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>On Linux every account shares one temp folder, so nothing from a document may be written straight into it.</summary>
public sealed class SharedTempFolderTests
{
    // These run on Windows only, where the folder belongs to the user, or write nothing from a document.
    private static readonly string[] Allowed =
    [
        "ExplorerOpenCommand.cs", "OfficeConversion.cs", "PrintRasterDocument.cs", "UpdateService.cs",
        "RenderRecovery.cs"   // reads the path to leave it out of a report
    ];

    [Fact]
    public void NothingWritesStraightIntoTheSharedTempFolder()
    {
        string folder = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(folder, "engine", "KillerPdf.Engine"))) folder = Path.GetDirectoryName(folder)!;
        string[] writers = [.. new[] { Path.Combine("engine", "KillerPdf.Engine"), "Controls", "Features", "Models", "Shell", "Services", Path.Combine("Linux", "Platform"), Path.Combine("Linux", "Kit") }
            .Select(part => Path.Combine(folder, part)).Where(Directory.Exists)
            .SelectMany(part => Directory.EnumerateFiles(part, "*.cs", SearchOption.AllDirectories))
            .Where(file => !Allowed.Contains(Path.GetFileName(file)) && !file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar))
            .Where(file => Regex.IsMatch(File.ReadAllText(file), @"GetTempPath\(|GetTempFileName\(|""/tmp"))
            .Select(file => Path.GetFileName(file))];
        Assert.Empty(writers);
    }

    // Who may open the folders is checked in the Linux tests.
    [Fact]
    public void AWorkingCopyIsInAFolderOfItsOwn()
    {
        string path = WorkingCopies.InPrivateFolder("test");
        string folder = Path.GetDirectoryName(path)!;
        Assert.NotEqual(Path.TrimEndingDirectorySeparator(Path.GetTempPath()), folder);
        Assert.True(Directory.Exists(folder));
        Assert.NotEqual(path, WorkingCopies.InPrivateFolder("test"));
    }

    [Fact]
    public void EveryScanGetsANewFolder()
    {
        string first = WorkingCopies.NewScanFolder(), second = WorkingCopies.NewScanFolder();
        try
        {
            Assert.NotEqual(first, second);
            Assert.Empty(Directory.EnumerateFileSystemEntries(first));
        }
        finally { Directory.Delete(first); Directory.Delete(second); }
    }
}
