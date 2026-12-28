using System.IO;
using KillerPDF.Services;
using Microsoft.Win32;
using Xunit;

namespace KillerPDF.Tests;

public sealed class FileAssociationRegistryTests : IDisposable
{
    private const string TestParent = @"Software\KillerPDF-Tests";
    private readonly string _keyPath = TestParent + @"\" + Guid.NewGuid().ToString("N");
    private readonly RegistryKey _root;
    private const string Exe = @"C:\Program Files\KillerPDF\KillerPDF.exe";

    public FileAssociationRegistryTests() => _root = Registry.CurrentUser.CreateSubKey(_keyPath);

    [Theory]
    [InlineData(".pdf", "KillerPDF.pdf")]
    [InlineData(".epub", "KillerPDF.epub")]
    [InlineData(".djvu", "KillerPDF.djvu")]
    [InlineData(".djv", "KillerPDF.djvu")]
    public void RegisteredTypesOpenInKillerPdfFromOpenWithAndDefaultApps(string extension, string progId)
    {
        FileAssociationRegistry.Register(_root, Exe, "KillerPDF", "killerpdf");

        using (var openWith = _root.OpenSubKey(@"Software\Classes\" + extension + @"\OpenWithProgids"))
            Assert.Contains(progId, openWith!.GetValueNames());
        using (var command = _root.OpenSubKey(@"Software\Classes\" + progId + @"\shell\open\command"))
            Assert.Equal("\"" + Exe + "\" \"%1\"", command!.GetValue(""));
        using (var supported = _root.OpenSubKey(@"Software\Classes\Applications\KillerPDF.exe\SupportedTypes"))
            Assert.Contains(extension, supported!.GetValueNames());
        using (var capabilities = _root.OpenSubKey(@"Software\KillerPDF\Capabilities\FileAssociations"))
            Assert.Equal(progId, capabilities!.GetValue(extension));
    }

    // Each kind of document has a picture of its own, in a file beside the program. A kind whose file is missing shows
    // the program's icon, and so do images, which have no picture.
    [Theory]
    [InlineData("KillerPDF.pdf", "pdf-file.ico")]
    [InlineData("KillerPDF.epub", "epub-file.ico")]
    [InlineData("KillerPDF.djvu", "djvu-file.ico")]
    public void EachKindOfDocumentShowsItsOwnIcon(string progId, string icon)
    {
        string folder = Directory.CreateTempSubdirectory("kp-file-icons").FullName;
        try
        {
            string exe = Path.Combine(folder, "KillerPDF.App.exe");
            File.WriteAllText(Path.Combine(folder, icon), "");

            FileAssociationRegistry.Register(_root, exe, "KillerPDF", "killerpdf");

            foreach (string kind in new[] { "KillerPDF.pdf", "KillerPDF.epub", "KillerPDF.djvu", "KillerPDF.image" })
                using (var shown = _root.OpenSubKey(@"Software\Classes\" + kind + @"\DefaultIcon"))
                    Assert.Equal(kind == progId ? "\"" + folder + @"\.\" + icon + "\",0" : exe + ",0", shown!.GetValue(""));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    // Explorer remembers an icon by the text of its path. Windows that are open during an update show a redrawn icon
    // only when that text is new. When a picture changes after 2.0.2 is out, add one more ".\" to
    // FileAssociationRegistry.IconPathSpelling, then put the new hash and the new spelling here.
    [Theory]
    [InlineData("pdf-file.ico", "4F10027C47250679D0BDEFBA14AAE6747EE2BC0DFDE030EC8769559C3A4219B0")]
    [InlineData("epub-file.ico", "96848E80DFB308BCAD2BF07516A508544EA9945A7A083D7A048867E3F095D243")]
    [InlineData("djvu-file.ico", "E4683C4F545D3E42BB8870A50814502DB8D003F76560CE83D66F4B6A88FE0B5A")]
    public void ARedrawnIconGetsAPathExplorerHasNotSeen(string icon, string picture)
    {
        Assert.Equal(@".\", FileAssociationRegistry.IconPathSpelling);
        byte[] file = File.ReadAllBytes(Path.Combine(ShellSource.Root(), "Resources", icon));
        Assert.Equal(picture, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(file)));
    }

    // An installed copy writes a missing icon file from the one inside the program.
    [Theory]
    [InlineData("pdf-file.ico")]
    [InlineData("epub-file.ico")]
    [InlineData("djvu-file.ico")]
    public void TheProgramCarriesEveryDocumentIcon(string icon)
        => Assert.Contains("<EmbeddedResource Include=\"Resources\\" + icon + "\" />", ShellSource.Read("KillerPDF.csproj"));

    // Setup writes its list of installed files from the package. An icon the package doesn't bring stays behind at uninstall.
    [Theory]
    [InlineData("payload-files.txt")]
    [InlineData("installed-payload-files.txt")]
    public void EveryPackageBringsTheDocumentIcons(string list)
    {
        string[] files = ShellSource.Read("build", list).Split('\n', StringSplitOptions.TrimEntries);
        string script = ShellSource.Read("build", "build-portable.ps1");
        Assert.All(FileAssociationRegistry.Types, type =>
        {
            Assert.Contains(type.IconFile, files);
            Assert.Contains("'" + type.IconFile + "'", script);
        });
    }

    // Windows asks the file type's shell verbs how to print: right-click Print, Start-Process -Verb Print and mail
    // clients printing an attachment use "print", and a print to a named printer uses "printto" with the printer as %2.
    // Both run KillerPDF's own headless print, which reads PDFs only.
    [Fact]
    public void PdfDocumentsPrintThroughKillerPdfFromTheShell()
    {
        FileAssociationRegistry.Register(_root, Exe, "KillerPDF", "killerpdf");

        using (var print = _root.OpenSubKey(@"Software\Classes\KillerPDF.pdf\shell\print\command"))
            Assert.Equal("\"" + Exe + "\" --print \"%1\" --shell", print?.GetValue(""));
        using (var printTo = _root.OpenSubKey(@"Software\Classes\KillerPDF.pdf\shell\printto\command"))
            Assert.Equal("\"" + Exe + "\" --print \"%1\" --printer \"%2\" --shell", printTo?.GetValue(""));
    }

    // A default chosen through Open with (or kept from an older version) points at the application key instead of the
    // ProgID, so the verbs go there too. That key also opens books, which the headless print cannot read, so its print
    // verbs apply to PDF files only.
    [Theory]
    [InlineData("KillerPDF.exe")]
    [InlineData("KillerPDF.App.exe")]
    public void ApplicationPrintVerbsApplyToPdfFilesOnly(string application)
    {
        FileAssociationRegistry.Register(_root, Exe, "KillerPDF", "killerpdf");

        string shell = @"Software\Classes\Applications\" + application + @"\shell\";
        foreach (string verb in new[] { "print", "printto" })
        {
            using var key = _root.OpenSubKey(shell + verb);
            Assert.Equal("System.FileExtension:=.pdf", key?.GetValue("AppliesTo"));
        }
        using (var print = _root.OpenSubKey(shell + @"print\command"))
            Assert.Equal("\"" + Exe + "\" --print \"%1\" --shell", print?.GetValue(""));
        using (var printTo = _root.OpenSubKey(shell + @"printto\command"))
            Assert.Equal("\"" + Exe + "\" --print \"%1\" --printer \"%2\" --shell", printTo?.GetValue(""));
    }

    [Theory]
    [InlineData("KillerPDF.epub")]
    [InlineData("KillerPDF.djvu")]
    public void BooksHaveNoPrintVerb(string progId)
    {
        FileAssociationRegistry.Register(_root, Exe, "KillerPDF", "killerpdf");

        Assert.Null(_root.OpenSubKey(@"Software\Classes\" + progId + @"\shell\print"));
        Assert.Null(_root.OpenSubKey(@"Software\Classes\" + progId + @"\shell\printto"));
    }

    [Fact]
    public void UnregisterRemovesOnlyKillerPdfEntries()
    {
        using (var other = _root.CreateSubKey(@"Software\Classes\.epub\OpenWithProgids"))
            other.SetValue("OtherReader.epub", Array.Empty<byte>(), RegistryValueKind.None);
        FileAssociationRegistry.Register(_root, Exe, "KillerPDF", "killerpdf");

        FileAssociationRegistry.Unregister(_root, "KillerPDF");

        using var openWith = _root.OpenSubKey(@"Software\Classes\.epub\OpenWithProgids");
        Assert.Equal(new[] { "OtherReader.epub" }, openWith!.GetValueNames());
        Assert.Null(_root.OpenSubKey(@"Software\Classes\KillerPDF.epub"));
        Assert.Null(_root.OpenSubKey(@"Software\Classes\KillerPDF.djvu"));
        Assert.Null(_root.OpenSubKey(@"Software\Classes\KillerPDF.pdf"));
    }

    // #513: Explorer hands the open verb's whole selection, with the Shift state of Shift+Enter, to KillerPDF's
    // command handler, started as a COM server. The command line stays for callers that read it directly.
    [Theory]
    [InlineData(@"Software\Classes\KillerPDF.pdf")]
    [InlineData(@"Software\Classes\KillerPDF.epub")]
    [InlineData(@"Software\Classes\KillerPDF.djvu")]
    [InlineData(@"Software\Classes\Applications\KillerPDF.exe")]
    [InlineData(@"Software\Classes\Applications\KillerPDF.App.exe")]
    public void OpeningFromExplorerGoesThroughTheCommandHandler(string classKey)
    {
        FileAssociationRegistry.Register(_root, Exe, "KillerPDF", "killerpdf", commandHandler: true);

        using (var open = _root.OpenSubKey(classKey + @"\shell\open"))
            Assert.Equal("Player", open!.GetValue("MultiSelectModel"));
        using (var command = _root.OpenSubKey(classKey + @"\shell\open\command"))
        {
            Assert.Equal("{CF1944D6-20B1-4AB0-B64C-C03F6AF2CD4C}", command!.GetValue("DelegateExecute"));
            Assert.Equal("\"" + Exe + "\" \"%1\"", command.GetValue(""));
        }
        using (var server = _root.OpenSubKey(@"Software\Classes\CLSID\{CF1944D6-20B1-4AB0-B64C-C03F6AF2CD4C}\LocalServer32"))
            Assert.Equal("\"" + Exe + "\" --explorer-open", server!.GetValue(""));
    }

    // An elevated caller never reads per-user COM classes, so a per-user DelegateExecute verb fails there with
    // "Class not registered" and nothing opens (checked on a test machine). A per-user copy keeps the plain command line,
    // and registering one clears a handler an earlier registration left behind.
    [Theory]
    [InlineData(@"Software\Classes\KillerPDF.pdf")]
    [InlineData(@"Software\Classes\KillerPDF.epub")]
    [InlineData(@"Software\Classes\KillerPDF.djvu")]
    [InlineData(@"Software\Classes\Applications\KillerPDF.exe")]
    [InlineData(@"Software\Classes\Applications\KillerPDF.App.exe")]
    public void APerUserCopyOpensThroughTheCommandLine(string classKey)
    {
        FileAssociationRegistry.Register(_root, Exe, "KillerPDF", "killerpdf", commandHandler: true);

        FileAssociationRegistry.Register(_root, Exe, "KillerPDF", "killerpdf");

        using (var command = _root.OpenSubKey(classKey + @"\shell\open\command"))
        {
            Assert.Null(command!.GetValue("DelegateExecute"));
            Assert.Equal("\"" + Exe + "\" \"%1\"", command.GetValue(""));
        }
        using (var open = _root.OpenSubKey(classKey + @"\shell\open"))
            Assert.Equal("Player", open!.GetValue("MultiSelectModel"));
        Assert.Null(_root.OpenSubKey(@"Software\Classes\CLSID"));
    }

    // Unregister leaves no empty extension keys behind, but a key another application still uses stays.
    [Fact]
    public void UnregisterRemovesEmptyExtensionKeysAndKeepsSharedOnes()
    {
        using (var shared = _root.CreateSubKey(@"Software\Classes\.pdf\OpenWithProgids"))
            shared.SetValue("Other.pdf", Array.Empty<byte>(), RegistryValueKind.None);
        FileAssociationRegistry.Register(_root, Exe, "KillerPDF", "killerpdf");

        FileAssociationRegistry.Unregister(_root, "KillerPDF");

        Assert.Null(_root.OpenSubKey(@"Software\Classes\.djvu"));
        Assert.Null(_root.OpenSubKey(@"Software\Classes\.djv"));
        Assert.Null(_root.OpenSubKey(@"Software\Classes\.epub"));
        using var pdf = _root.OpenSubKey(@"Software\Classes\.pdf\OpenWithProgids");
        Assert.Equal(new[] { "Other.pdf" }, pdf!.GetValueNames());
    }

    [Fact]
    public void OnlyTheMachineInstallAsksForTheCommandHandler()
    {
        string app = ShellSource.Read("App.xaml.cs");
        Assert.Contains("commandHandler: machine", app, StringComparison.Ordinal);
    }

    [Fact]
    public void UnregisterRemovesTheCommandHandler()
    {
        FileAssociationRegistry.Register(_root, Exe, "KillerPDF", "killerpdf", commandHandler: true);

        FileAssociationRegistry.Unregister(_root, "KillerPDF");

        Assert.Null(_root.OpenSubKey(@"Software\Classes\CLSID\{CF1944D6-20B1-4AB0-B64C-C03F6AF2CD4C}"));
        Assert.Null(_root.OpenSubKey(@"Software\Classes\CLSID"));
    }

    public static TheoryData<string> ImageExtensions => [".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff"];

    // #480: images list KillerPDF under Open with, which makes a new PDF from them. The user's own image
    // viewer stays the default: the extension's default ProgID is untouched and Default apps is not offered it.
    [Theory]
    [MemberData(nameof(ImageExtensions))]
    public void ImagesOfferKillerPdfInOpenWithWithoutBecomingTheDefault(string extension)
    {
        using (var type = _root.CreateSubKey(@"Software\Classes\" + extension))
            type.SetValue("", "OtherViewer.image");
        FileAssociationRegistry.Register(_root, Exe, "KillerPDF", "killerpdf");

        using (var type = _root.OpenSubKey(@"Software\Classes\" + extension))
            Assert.Equal("OtherViewer.image", type!.GetValue(""));
        using (var openWith = _root.OpenSubKey(@"Software\Classes\" + extension + @"\OpenWithProgids"))
            Assert.Contains("KillerPDF.image", openWith!.GetValueNames());
        using (var open = _root.OpenSubKey(@"Software\Classes\KillerPDF.image\shell\open"))
            Assert.Equal("Player", open!.GetValue("MultiSelectModel"));
        using (var command = _root.OpenSubKey(@"Software\Classes\KillerPDF.image\shell\open\command"))
            Assert.Equal("\"" + Exe + "\" \"%1\"", command!.GetValue(""));
        foreach (string application in new[] { "KillerPDF.exe", "KillerPDF.App.exe" })
            using (var supported = _root.OpenSubKey(@"Software\Classes\Applications\" + application + @"\SupportedTypes"))
                Assert.Contains(extension, supported!.GetValueNames());
        using (var capabilities = _root.OpenSubKey(@"Software\KillerPDF\Capabilities\FileAssociations"))
            Assert.DoesNotContain(extension, capabilities!.GetValueNames());
    }

    // #479: right-click an image, Save as KillerPDF, and the PDF is written beside it without a window.
    [Theory]
    [MemberData(nameof(ImageExtensions))]
    public void ImagesHaveASaveAsKillerPdfVerb(string extension)
    {
        FileAssociationRegistry.Register(_root, Exe, "KillerPDF", "killerpdf", "Als KillerPDF speichern");

        using var verb = _root.OpenSubKey(@"Software\Classes\SystemFileAssociations\" + extension + @"\shell\KillerPDF.ImagesToPdf");
        Assert.Equal("Als KillerPDF speichern", verb!.GetValue("MUIVerb"));
        Assert.Equal(Exe + ",0", verb.GetValue("Icon"));
        Assert.Equal("Player", verb.GetValue("MultiSelectModel"));
        using var command = verb.OpenSubKey("command");
        Assert.Equal("\"" + Exe + "\" --images-to-pdf \"%1\"", command!.GetValue(""));
    }

    [Fact]
    public void SaveAsKillerPdfHasAnEnglishLabelByDefault()
    {
        FileAssociationRegistry.Register(_root, Exe, "KillerPDF", "killerpdf");

        using var verb = _root.OpenSubKey(@"Software\Classes\SystemFileAssociations\.png\shell\KillerPDF.ImagesToPdf");
        Assert.Equal("Save as KillerPDF", verb!.GetValue("MUIVerb"));
    }

    [Fact]
    public void UnregisterRemovesEveryImageEntryAndKeepsOtherApplications()
    {
        using (var other = _root.CreateSubKey(@"Software\Classes\.jpg\OpenWithProgids"))
            other.SetValue("OtherViewer.jpg", Array.Empty<byte>(), RegistryValueKind.None);
        using (var other = _root.CreateSubKey(@"Software\Classes\SystemFileAssociations\.jpg\shell\OtherEdit\command"))
            other.SetValue("", "other.exe \"%1\"");
        FileAssociationRegistry.Register(_root, Exe, "KillerPDF", "killerpdf");

        FileAssociationRegistry.Unregister(_root, "KillerPDF");

        using (var openWith = _root.OpenSubKey(@"Software\Classes\.jpg\OpenWithProgids"))
            Assert.Equal(new[] { "OtherViewer.jpg" }, openWith!.GetValueNames());
        using (var shell = _root.OpenSubKey(@"Software\Classes\SystemFileAssociations\.jpg\shell"))
            Assert.Equal(new[] { "OtherEdit" }, shell!.GetSubKeyNames());
        Assert.Null(_root.OpenSubKey(@"Software\Classes\KillerPDF.image"));
        foreach (string extension in new[] { ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff" })
        {
            Assert.Null(_root.OpenSubKey(@"Software\Classes\" + extension));
            Assert.Null(_root.OpenSubKey(@"Software\Classes\SystemFileAssociations\" + extension));
        }
    }

    // A per-user install often starts without any of these keys, so none of them may outlive Unregister.
    [Fact]
    public void UnregisterLeavesNoImageKeyOnAFreshRoot()
    {
        FileAssociationRegistry.Register(_root, Exe, "KillerPDF", "killerpdf");

        FileAssociationRegistry.Unregister(_root, "KillerPDF");

        Assert.Null(_root.OpenSubKey(@"Software\Classes\SystemFileAssociations"));
        Assert.Null(_root.OpenSubKey(@"Software\Classes\KillerPDF.image"));
        foreach (string extension in new[] { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff" })
            Assert.Null(_root.OpenSubKey(@"Software\Classes\" + extension));
    }

    public void Dispose()
    {
        _root.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree(_keyPath, throwOnMissingSubKey: false);
        using var parent = Registry.CurrentUser.OpenSubKey(TestParent, writable: true);
        if (parent is { SubKeyCount: 0, ValueCount: 0 })
            Registry.CurrentUser.DeleteSubKey(TestParent, throwOnMissingSubKey: false);
    }
}
