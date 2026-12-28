using System;
using System.IO;
using System.Linq;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Security;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>A save replaces a file only while it is the version the save was allowed to replace, up to the last moment.</summary>
public sealed class GuardedSaveTests : IDisposable
{
    private const string Owner = "owner-password";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "KillerPDF-guard-" + Guid.NewGuid().ToString("N"));
    private readonly string _target, _finished;
    private static readonly byte[] Theirs = Plain(5);

    public GuardedSaveTests()
    {
        Directory.CreateDirectory(_folder);
        (_target, _finished) = (Path.Combine(_folder, "target.pdf"), Path.Combine(_folder, "finished.pdf"));
        File.WriteAllBytes(_finished, Plain(3));
    }

    public void Dispose() => Directory.Delete(_folder, true);

    private static byte[] Plain(int pages)
    {
        var builder = new PdfDocumentBuilder();
        for (int i = 0; i < pages; i++) builder.AddBlankPage(200, 200);
        return builder.Build();
    }

    // The new file is on the disk already when the other program writes: the last moment there is.
    private AtomicFileOutput.FileOperations ChangingAtTheLastMoment(bool canSwap = true)
    {
        var real = new AtomicFileOutput.FileOperations();
        return new AtomicFileOutput.FileOperations
        {
            FlushToDisk = stream => { real.FlushToDisk(stream); File.WriteAllBytes(_target, Theirs); },
            Replace = canSwap ? real.Replace : (_, _, _) => throw new PlatformNotSupportedException()
        };
    }

    private void Nothing(OpenedProtection protection, FileRevision? approved, AtomicFileOutput.FileOperations files)
    {
        using (AtomicFileOutput.UseFileOperations(files))
            Assert.Throws<FileChangedException>(() =>
                GuardedSave.Over(_target, approved, () => ProtectedDocumentFiles.Publish(_finished, _target, protection), out _));
        Assert.Equal(Theirs, File.ReadAllBytes(_target));
        Assert.Equal(2, Directory.GetFiles(_folder).Length);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFileThatChangesWhileTheNewOneIsWrittenStays(bool canSwap)
    {
        File.WriteAllBytes(_target, Plain(1));
        Nothing(OpenedProtection.None, FileRevision.Capture(_target), ChangingAtTheLastMoment(canSwap));
    }

    [Fact]
    public void SoDoesOneThatIsSavedWithItsEncryption()
    {
        File.WriteAllBytes(_target, new PdfDocumentBuilder().SetPasswordEncryption(new PdfPasswordEncryptionOptions
        {
            UserPassword = "", OwnerPassword = Owner
        }).AddBlankPage(200, 200).Build());
        OpenedProtection protection = OpenedProtection.Capture(_target, null);
        Assert.True(protection.KeepsEncryption);
        Nothing(protection, FileRevision.Capture(_target), ChangingAtTheLastMoment());
    }

    [Fact]
    public void AFileThatAppearsUnderANewNameStays() =>
        Nothing(OpenedProtection.None, null, ChangingAtTheLastMoment());

    [Fact]
    public void AnUnchangedFileIsReplacedAndTheResultIsWhatTheTabKnows()
    {
        File.WriteAllBytes(_target, Plain(1));
        GuardedSave.Over(_target, FileRevision.Capture(_target),
            () => ProtectedDocumentFiles.Publish(_finished, _target, OpenedProtection.None), out FileRevision? written);
        Assert.Equal(File.ReadAllBytes(_finished), File.ReadAllBytes(_target));
        Assert.False(FileRevision.ConflictsWith(written, _target));
        File.WriteAllBytes(_target, Theirs);
        Assert.True(FileRevision.ConflictsWith(written, _target));
    }

    // Written again by another program right after the save: that version was never seen here either.
    [Fact]
    public void AChangeRightAfterTheSaveIsStillAChange()
    {
        File.WriteAllBytes(_target, Plain(1));
        var real = new AtomicFileOutput.FileOperations();
        FileRevision? written;
        using (AtomicFileOutput.UseFileOperations(new AtomicFileOutput.FileOperations
        {
            Replace = (source, destination, backup) => { real.Replace(source, destination, backup); File.WriteAllBytes(_target, Theirs); }
        }))
            GuardedSave.Over(_target, FileRevision.Capture(_target),
                () => ProtectedDocumentFiles.Publish(_finished, _target, OpenedProtection.None), out written);
        Assert.True(FileRevision.ConflictsWith(written, _target));
    }

    [Fact]
    public void AFileThatIsGoneIsWrittenAgain()
    {
        File.WriteAllBytes(_target, Plain(1));
        FileRevision? approved = FileRevision.Capture(_target);
        File.Delete(_target);
        GuardedSave.Over(_target, approved, () => ProtectedDocumentFiles.Publish(_finished, _target, OpenedProtection.None), out _);
        Assert.Equal(File.ReadAllBytes(_finished), File.ReadAllBytes(_target));
    }

    // A new way of saving has to come through the guard, or a newer file goes without a word.
    [Fact]
    public void EveryWayTheWindowWritesADocumentIsGuarded()
    {
        string folder = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(folder, "KillerPDF.csproj"))) folder = Path.GetDirectoryName(folder)!;
        foreach (string file in new[] { "FileOperations.cs", "CertifiedFormSave.cs" })
            foreach (string line in File.ReadLines(Path.Combine(folder, "Shell", file)).Where(line =>
                (line.Contains("ProtectedDocumentFiles.Publish(") || line.Contains("ReplaceFileAtomically("))
                && !line.TrimStart().StartsWith("//", StringComparison.Ordinal)))
                Assert.Contains("PublishOver(", line, StringComparison.Ordinal);
        Assert.Contains("GuardedSave.Over(output, approved,", File.ReadAllText(Path.Combine(folder, "Shell", "ReduceSize.cs")), StringComparison.Ordinal);
        foreach (string file in new[] { "SignDocumentDialog.cs", "ProtectDocumentDialog.cs" })
            Assert.Contains("OutputOverwrite.Publish(this,", File.ReadAllText(Path.Combine(folder, "Controls", file)), StringComparison.Ordinal);
    }

    // The state is taken before the file is read, so a change in between counts as one.
    [Fact]
    public void OpeningNotesTheFileBeforeItReadsIt()
    {
        string folder = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(folder, "KillerPDF.csproj"))) folder = Path.GetDirectoryName(folder)!;
        string source = File.ReadAllText(Path.Combine(folder, "Shell", "FileOperations.cs"));
        string open = source[source.IndexOf("private void OpenFile(string path)", StringComparison.Ordinal)..];
        int noted = open.IndexOf("_revisionsBeforeReading[path] = Services.FileRevision.Capture(path);", StringComparison.Ordinal);
        Assert.InRange(noted, 0, open.IndexOf("File.ReadAllBytes(path)", StringComparison.Ordinal));
    }
}
