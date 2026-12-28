using System.Collections.Concurrent;
using KillerPDF.Features;
using KillerPDF.Services;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Security;
using Xunit;

namespace KillerPDF.Linux.Tests;

/// <summary>Every account on a Linux computer reads /tmp, so what a document is worked on in may only be where the user alone gets.</summary>
[System.Runtime.Versioning.SupportedOSPlatform("linux")]
public sealed class PrivateWorkingCopyTests
{
    private const UnixFileMode Mine = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    [Fact]
    public void RewritingAProtectedPdfPutsNoCopyInTheSharedFolder()
    {
        string home = Directory.CreateTempSubdirectory("kp-test-").FullName;
        try
        {
            string source = Path.Combine(home, "protected.pdf");
            File.WriteAllBytes(source, new PdfDocumentBuilder()
                .SetPasswordEncryption(new PdfPasswordEncryptionOptions { UserPassword = "reader", OwnerPassword = "owner", AllowDocumentModification = true })
                .AddPage(200, 200, "q 0 0 50 50 re f Q"u8.ToArray()).Build());

            var seen = new ConcurrentBag<string>();
            using var watcher = new FileSystemWatcher(Path.GetTempPath(), "*.pdf*") { IncludeSubdirectories = false };
            watcher.Created += (_, made) => seen.Add(made.Name!);
            watcher.EnableRaisingEvents = true;

            Assert.NotNull(CliProtectionGate.OpenForRewrite(source, "reader", out OpenedProtection protection, out _));
            Assert.NotEmpty(CliProtectionGate.SealRewrite(new PdfDocumentBuilder().AddBlankPage().Build(), protection));

            // One more file, so that the watcher is known to have seen everything before it.
            string last = Path.Combine(Path.GetTempPath(), $"kp-test-{Guid.NewGuid():N}.pdf");
            File.WriteAllText(last, "");
            File.Delete(last);
            Assert.True(SpinWait.SpinUntil(() => seen.Contains(Path.GetFileName(last)), TimeSpan.FromSeconds(10)));
            Assert.DoesNotContain(seen, name => name.StartsWith("killerpdf", StringComparison.OrdinalIgnoreCase));
        }
        finally { Directory.Delete(home, recursive: true); }
    }

    [Fact]
    public void OnlyTheUserOpensTheFoldersForCopiesAndScans()
    {
        string scan = WorkingCopies.NewScanFolder();
        try
        {
            Assert.Equal(Mine, File.GetUnixFileMode(scan));
            Assert.Equal(Mine, File.GetUnixFileMode(Path.GetDirectoryName(WorkingCopies.InPrivateFolder("test"))!));
        }
        finally { Directory.Delete(scan); }
    }

    [Fact]
    public void TheAppsOwnFolderForCopiesIsClosedToo()
    {
        string session = Path.GetDirectoryName(App.MakeTempFile("test"))!;
        Assert.Equal(Mine, File.GetUnixFileMode(Path.GetDirectoryName(session)!));
    }
}
