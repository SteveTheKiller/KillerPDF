using Xunit;

namespace KillerPDF.Tests;

/// <summary>On Linux, Open containing folder asks the file manager to show the file selected, through the freedesktop
/// FileManager1 call (Linux/Platform/FolderShow.cs).</summary>
public sealed class LinuxFolderShowTests
{
    [Fact]
    public void TheFileIsNamedAsAnEncodedUriInTheShowItemsCall()
    {
        string[] call = FolderShow.ShowItemsArguments("/home/a b/résumé #1.pdf");

        Assert.Equal(["call", "--session", "--dest", "org.freedesktop.FileManager1", "--object-path", "/org/freedesktop/FileManager1",
            "--method", "org.freedesktop.FileManager1.ShowItems", "['file:///home/a%20b/r%C3%A9sum%C3%A9%20%231.pdf']", "''"], call);
    }

    [Fact]
    public void AQuoteInTheNameCannotEndTheList()
    {
        string[] call = FolderShow.ShowItemsArguments("/tmp/it's.pdf");

        Assert.Equal("['file:///tmp/it%27s.pdf']", call[8]);
    }
}
