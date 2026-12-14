using System.IO;
using System.Xml.Linq;
using Xunit;

namespace KillerPDF.Tests;

// The Restore last session bar names one stored file in the singular: "(1 file)", never "(1 files)".
public class RestoreSessionPromptTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static string? Value(string file, string key) =>
        XDocument.Load(file).Root!.Elements()
            .FirstOrDefault(e => (string?)e.Attribute(Xaml + "Key") == key)?.Value;

    [Fact]
    public void EveryLanguageHasASingularPrompt()
    {
        foreach (string file in Directory.GetFiles(Path.Combine(ShellSource.Root(), "Strings"), "*.xaml"))
        {
            string? one = Value(file, "Str_RestoreSession_PromptOne");
            Assert.False(one is null, Path.GetFileName(file) + " has no Str_RestoreSession_PromptOne");
            Assert.Contains("{0}", one, StringComparison.Ordinal);
        }
        string english = Path.Combine(ShellSource.Root(), "Strings", "en-US.xaml");
        Assert.Equal("Restore last session ({0} file)?", Value(english, "Str_RestoreSession_PromptOne"));
    }

    // The restored page reports its own number as it draws, right after the files that were not reopened are named.
    [Fact]
    public void TheMissingFilesMessageStaysLongEnoughToRead()
    {
        string restore = ShellSource.Read("Shell", "SessionRestore.cs");
        Assert.Contains("SetStatusHeld(string.Format(Loc(\"Str_St_SessionMissing\")", restore, StringComparison.Ordinal);
    }

    [Fact]
    public void OneStoredFileUsesTheSingularPrompt()
    {
        string notice = ShellSource.Read("Controls", "Viewer", "PdfViewer.SessionNotice.cs");
        Assert.Contains("fileCount == 1 ? \"Str_RestoreSession_PromptOne\" : \"Str_RestoreSession_Prompt\"", notice, StringComparison.Ordinal);
    }
}
