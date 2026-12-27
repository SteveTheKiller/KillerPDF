using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

// After an edit the superseded working copy is deleted unless something still names it (BF-A005). A tab
// that has not loaded yet names it by DeferredPath, and a tab opened on a recovered or temp copy names it
// by OriginalFile; both would lose their file if only CurrentFile counted.
public sealed class WorkingCopyReferencesTests
{
    private const string Copy = @"C:\Temp\KillerPDF\edit-1.pdf";

    private static WorkingCopyReferences.SessionFiles Other(string? current = null, string? original = null, string? deferred = null)
        => new(current, original, deferred, IsEdited: false);

    [Fact]
    public void NothingNamingTheCopyLetsItGo()
    {
        Assert.False(WorkingCopyReferences.InUse(Copy,
            [Other(@"C:\Temp\KillerPDF\other.pdf", @"C:\Docs\a.pdf"), new(Copy, @"C:\Docs\b.pdf", null, IsEdited: true)],
            [@"C:\Docs\c.pdf", null]));
    }

    [Fact]
    public void AnotherTabsCurrentFileKeepsIt()
        => Assert.True(WorkingCopyReferences.InUse(Copy, [Other(current: Copy.ToUpperInvariant())], []));

    [Fact]
    public void AnotherTabsDeferredPathKeepsIt()
        => Assert.True(WorkingCopyReferences.InUse(Copy, [Other(deferred: Copy)], []));

    [Fact]
    public void AnotherTabsOriginalFileKeepsIt()
        => Assert.True(WorkingCopyReferences.InUse(Copy, [Other(original: Copy)], []));

    [Fact]
    public void TheEditedTabsOwnOriginalFileKeepsItButItsStaleCurrentFileDoesNot()
    {
        Assert.True(WorkingCopyReferences.InUse(Copy, [new(null, Copy, null, IsEdited: true)], []));
        Assert.False(WorkingCopyReferences.InUse(Copy, [new(Copy, @"C:\Docs\b.pdf", null, IsEdited: true)], []));
    }

    [Fact]
    public void ALiveFileOfAnotherWindowKeepsIt()
        => Assert.True(WorkingCopyReferences.InUse(Copy, [], [null, Copy]));

    [Fact]
    public void AnotherTabsCompleteSourceKeepsIt()
        => Assert.True(WorkingCopyReferences.InUse(Copy, [new(null, null, null, IsEdited: false, CompleteSource: Copy)], []));

    // #495: a closed tab gives back every copy it took that no open tab or pane still names.
    [Fact]
    public void AClosedTabReleasesOnlyCopiesNothingElseNames()
    {
        const string current = @"C:\Temp\KillerPDF\current.pdf";
        const string complete = @"C:\Temp\KillerPDF\complete.pdf";
        const string decrypted = @"C:\Temp\KillerPDF\dec.pdf";
        const string shared = @"C:\Temp\KillerPDF\shared.pdf";
        const string live = @"C:\Temp\KillerPDF\live.pdf";
        IReadOnlyList<string> releasable = WorkingCopyReferences.Releasable(
            [current, complete, decrypted, shared, live],
            [new(null, null, null, IsEdited: false, CompleteSource: shared)],
            [live, null]);
        Assert.Equal([current, complete, decrypted], releasable);
    }

    [Fact]
    public void ClosingATabAndSavingReleaseTheirCopies()
    {
        string tabs = ShellSource.Read("Controls", "Viewer", "PdfViewer.Tabs.cs");
        string close = ShellSource.Between(tabs, "private void RemoveClosedTab(DocumentSession s)", "private void CloseAllTabs()");
        Assert.Equal(2, close.Split("ReleaseClosedTab(s)").Length - 1);
        string save = ShellSource.Read("Shell", "FileOperations.cs");
        Assert.Contains("DeleteWorkingCopy(tempEdited);", save);
        Assert.Contains("DeleteWorkingCopy(tempSaved);", save);
        Assert.Contains("ReleaseSuperseded(", save);
        string teardown = ShellSource.Read("Shell", "WindowTeardown.cs");
        Assert.Contains("ReleaseUnreferencedTemps(released, closing: this);", teardown);
    }

    // A certified form save replaces the tab's complete copy too, so it lets the old one go like every other save.
    [Fact]
    public void ACertifiedFormSaveReleasesTheCompleteCopyItReplaces()
    {
        string certified = ShellSource.Read("Shell", "CertifiedFormSave.cs");
        string save = ShellSource.Between(certified, "private bool TrySaveCertifiedFormFill(", "catch (Exception error)");
        int capture = save.IndexOf("string? previousComplete = _completeDocumentSource?.Path;", StringComparison.Ordinal);
        int replace = save.IndexOf("_completeDocumentSource = complete;", StringComparison.Ordinal);
        int release = save.IndexOf("ReleaseSuperseded(_currentFile, previousComplete);", StringComparison.Ordinal);
        Assert.True(capture >= 0 && capture < replace, "the old complete copy is not captured before it is replaced");
        Assert.True(release > replace, "the replaced complete copy is never released");
    }

    [Fact]
    public void TheWindowFeedsEveryNameIntoTheCheck()
    {
        string reload = ShellSource.Read("Shell", "TempReload.cs");
        string check = ShellSource.Between(reload, "private bool WorkingCopyInUse(string path)", "private static void DeleteWorkingCopy(");
        Assert.Contains("WorkingCopyReferences.InUse(path", check);
        foreach (string name in new[] { "session.CurrentFile", "session.OriginalFile", "session.DeferredPath", "window._currentFile", "window._originalFile", "_originalFile" })
            Assert.Contains(name, check);
    }
}
