using System.IO;
using System.Text.RegularExpressions;
using KillerPdf.Engine.Documents;
using KillerPDF.Services;
using Xunit;
using static KillerPDF.Tests.CliDamagedFileTests;

namespace KillerPDF.Tests;

/// <summary>
/// The window's side of <see cref="CliDamagedFileTests"/>: the members every window edit, import, snapshot and
/// save goes through, on a PDF with a damaged object the strict open does not notice.
/// </summary>
public sealed class DamagedObjectTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("killerpdf-damaged-object-").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    public static TheoryData<Damage> Kinds() =>
        [Damage.RepeatedKey, Damage.KeyWithNoValue, Damage.StrayNumberAndWrongLength];

    [Fact]
    public void AnEditOfAHealthyFileRunsOnceOnTheFileAsItWas()
    {
        byte[] healthy = Pdf(true, Damage.None);
        string path = Write(healthy);
        int runs = 0;

        PdfEngineIntegration.EditWorkingCopy(path, _ => Assert.Fail("Nothing was damaged."), copy =>
        {
            runs++;
            Assert.Equal(healthy, File.ReadAllBytes(copy));
            PdfEngineIntegration.RotatePages(copy, [0], 90);
        });

        Assert.Equal(1, runs);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void AnEditStoppedByDamageRunsAgainOnAMendedCopyOfTheFileAsItWas(Damage damage)
    {
        byte[] damaged = Pdf(true, damage);
        string path = Write(damaged);
        int runs = 0;

        PdfEngineIntegration.EditWorkingCopy(path, copy => File.WriteAllBytes(copy, damaged), copy =>
        {
            // A first try that got halfway must leave nothing behind.
            if (++runs == 1) PdfEngineIntegration.RotatePages(Write(damaged, "other.pdf"), [0], 90);
            PdfEngineIntegration.RotatePages(copy, [0], 90);
        });

        Assert.Equal(2, runs);
        PdfDocument result = PdfDocument.Open(File.ReadAllBytes(path));
        Assert.Equal([90, 0], PdfPageInformation.Read(result).Select(page => page.Rotation));
        Assert.Equal(4, Kept(path));
    }

    [Fact]
    public void ARestoreThatFailsLeavesTheDamageAsTheReason()
    {
        byte[] damaged = Pdf(true, Damage.RepeatedKey);
        string path = Write(damaged);

        Exception failure = Assert.ThrowsAny<Exception>(() => PdfEngineIntegration.EditWorkingCopy(path,
            _ => throw new IOException("The copy could not be written again."),
            copy => PdfEngineIntegration.RotatePages(copy, [0], 90)));

        Assert.True(PdfEngineIntegration.IsParserDamage(failure), failure.ToString());
    }

    [Fact]
    public void AnEditThatFailsForAnotherReasonIsNotRunAgain()
    {
        string path = Write(Pdf(true, Damage.RepeatedKey));
        int runs = 0;

        Assert.Throws<InvalidOperationException>(() => PdfEngineIntegration.EditWorkingCopy(path,
            _ => Assert.Fail("Nothing was damaged."), _ => { runs++; throw new InvalidOperationException("no"); }));

        Assert.Equal(1, runs);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void ADamagedSignedFileIsNeverMended(Damage damage)
    {
        byte[] damaged = Pdf(true, damage, signed: true);
        string path = Write(damaged);

        Exception failure = Assert.ThrowsAny<Exception>(() => PdfEngineIntegration.EditWorkingCopy(path,
            copy => File.WriteAllBytes(copy, damaged), copy => PdfEngineIntegration.RotatePages(copy, [0], 90)));
        Assert.True(PdfEngineIntegration.IsParserDamage(failure), failure.ToString());
        Assert.Equal(damaged, File.ReadAllBytes(path));

        PdfEngineIntegration.MendDamagedCopy(path);
        Assert.Equal(damaged, File.ReadAllBytes(path));
        Assert.Same(damaged, PdfEngineIntegration.MendedSource(damaged));
    }

    [Fact]
    public void AHealthyFileKeepsItsBytes()
    {
        byte[] healthy = Pdf(true, Damage.None);
        string path = Write(healthy);

        PdfEngineIntegration.MendDamagedCopy(path);
        PdfEngineIntegration.RepairHarmlessSaveArtifacts(path);
        PdfEngineIntegration.PrepareThrowawayCopy(path);

        Assert.Equal(healthy, File.ReadAllBytes(path));
        Assert.Same(healthy, PdfEngineIntegration.MendedSource(healthy));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void SigningSaysWhenItWouldSignAMendedCopy(Damage damage)
    {
        Assert.True(PdfEngineIntegration.SigningMends(Write(Pdf(true, damage))));
        Assert.False(PdfEngineIntegration.SigningMends(Write(Pdf(true, Damage.None), "healthy.pdf")));
        Assert.False(PdfEngineIntegration.SigningMends(Write(Pdf(true, damage, signed: true), "signed.pdf")));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void ASnapshotOrSavedCopyReadsStrictlyAndKeepsItsText(Damage damage)
    {
        Action<string>[] ways = [PdfEngineIntegration.MendDamagedCopy,
            path => PdfEngineIntegration.RepairHarmlessSaveArtifacts(path), PdfEngineIntegration.PrepareThrowawayCopy];
        foreach (Action<string> prepare in ways)
        {
            string path = Write(Pdf(true, damage));
            prepare(path);

            PdfEngineIntegration.RotatePages(path, [0], 90);
            Assert.Equal(4, Kept(path));
        }
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void PagesComeOutOfADamagedFile(Damage damage)
    {
        string source = Write(Pdf(true, damage)), output = Path.Combine(_folder, "out.pdf");

        PdfEngineIntegration.ExtractPages(source, output, [0, 1], new Dictionary<int, int>());
        Assert.Equal(4, Kept(output));

        PdfEngineIntegration.ValidateImportable(source);
        string target = Write(Pdf(false, Damage.None), "target.pdf");
        PdfEngineIntegration.InsertDocuments(target, [new PdfEngineIntegration.ImportedDocument(source, [0, 0])], 1);
        Assert.Equal(8, Kept(target));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void ALineOfADamagedPageIsRewritten(Damage damage)
    {
        string path = Write(Pdf(true, damage));
        var line = new PdfContentBounds(70, 690, 400, 730);

        Assert.NotNull(PdfEngineIntegration.InspectTextLine(path, 0, line));
        PdfEngineIntegration.ReplaceTextLine(path, new PdfTextLineEdit(0, line, "Kept heading gamma"));

        Assert.Contains("gamma", Text(path));
        Assert.Equal(4, Kept(path));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void HiddenInformationComesOutOfADamagedFile(Damage damage)
    {
        string path = Write(Pdf(true, damage));

        // Healthy or not, this file's tags refuse a flattened layer, and a removed comment or field.
        PdfEngineIntegration.SanitizeFile(path, new PdfEngineIntegration.SanitizeChoices(
            Comments: false, Attachments: true, FormFields: false, HiddenLayers: false, Scripts: true, Links: true, Bookmarks: true));

        Assert.Empty(PdfAttachmentReader.Read(PdfDocument.Open(File.ReadAllBytes(path))));
        Assert.Equal(4, Kept(path));

        string plain = Write(Pdf(false, damage), "plain.pdf");
        PdfEngineIntegration.SanitizeFile(plain, new PdfEngineIntegration.SanitizeChoices(
            Comments: true, Attachments: true, FormFields: true, HiddenLayers: true, Scripts: true, Links: true, Bookmarks: true));

        Assert.Empty(PdfCommentReader.Read(PdfDocument.Open(File.ReadAllBytes(plain))));
        Assert.Equal(4, Kept(plain));
    }

    // Strict opens in the app, by file. The strict open passes a file with a damaged object and whatever reads that
    // object later stops, so each one here is either an edit that EditWorkingCopy runs again, or reads bytes that
    // were mended or that the app wrote. Read a user's file with PdfEngineIntegration.OpenForReading, and work on one
    // through EditWorkingCopy, ReadMendingDamage, MendedSource or MendDamagedCopy. Then change the number here.
    private static readonly Dictionary<string, int> StrictOpens = new(StringComparer.Ordinal)
    {
        ["Controls/AccessibilityReviewDialog.cs"] = 1,       // the mended review snapshot
        ["Controls/ParagraphEditDialog.cs"] = 1,             // a preview the editor wrote
        ["Controls/ProductionPreviewDialog.cs"] = 1,         // a layout the app wrote
        ["Controls/SignDocumentDialog.cs"] = 1,              // mended bytes
        ["Controls/Viewer/PdfViewer.SourceImages.cs"] = 2,  // edits run by SaveTempAndReload
        ["Features/Cli/BatchRunner.cs"] = 1,                 // the conformance resave, which reports damage
        ["Features/Cli/CliProtectionGate.cs"] = 1,           // a decrypted file, which is never mended
        ["Features/Cli/CliRunner.Content.cs"] = 5,           // mended bytes and edits run by CliWriteEditedCopy
        ["Features/Cli/CliRunner.Convert.cs"] = 1,           // a converted file the app wrote
        ["Features/Cli/CliRunner.Sign.cs"] = 1,              // mended bytes
        ["Features/Cli/CliRunner.Structure.cs"] = 1,        // an edit run by CliWriteEditedCopy
        ["Services/AccessibilityReviewSource.cs"] = 1,       // the mended review snapshot
        ["Services/PageSplit.cs"] = 1,                       // the mended saved copy
        ["Services/PageTransformGeometry.cs"] = 1,           // an edit run by SaveTempAndReload
        ["Services/PdfAnnotationImageSource.cs"] = 2,        // a picture the app wrote
        ["Services/PdfDataMergeWorkflow.cs"] = 2,            // the mended template
        ["Services/PdfEngineBurn.cs"] = 5,                   // the saved copy
        ["Services/PdfEngineIntegration.DamagedSave.cs"] = 10, // the members named above, and the working copy a save would write
        ["Services/PdfEngineIntegration.Sanitize.cs"] = 2,   // run by ReadMendingDamage, and links the editor took out
        ["Services/PdfEngineIntegration.cs"] = 77,          // edits of a working copy
        ["Services/PdfImport.cs"] = 1,                       // hints an import does without
        ["Services/PdfOverlayAnnotations.cs"] = 3,           // the saved copy
        ["Services/PdfWorkingDocument.cs"] = 1,              // picture selection, which skips a page it cannot read
        ["Services/Signing/PdfSigner.cs"] = 1,               // mended bytes
        ["Services/StampPreviewMarkup.cs"] = 2,              // a preview that falls back to one bitmap
        ["Services/WatchedFolderService.cs"] = 1,            // mended bytes
        ["Shell/AccessibilityRepairs.cs"] = 1,               // the mended exchange snapshot
        ["Shell/AccessibilityReview.cs"] = 1,                // a repair the app wrote
        ["Shell/DataExchange.cs"] = 2,                       // the mended exchange snapshot
        ["Shell/DocumentRepairs.cs"] = 3,                    // the mended exchange snapshot
        ["Shell/DocumentTools.cs"] = 1,                      // the mended saved copy
        ["Shell/FileOperations.cs"] = 1,                     // measurements, which stay in the page when unread
        ["Shell/FormTools.cs"] = 4,                          // the mended exchange snapshot and its edits
        ["Shell/GuidedTasks.cs"] = 2,                        // the mended saved copy
        ["Shell/ParagraphEditing.cs"] = 1,                   // the mended saved copy
        ["Shell/ProductionTools.cs"] = 1                     // mended bytes
    };

    [Fact]
    public void AStrictOpenOfAUsersFileIsApprovedHere()
    {
        string root = RepositoryRoot();
        IEnumerable<string> files = Directory.EnumerateFiles(root, "*.cs").Concat(
            new[] { "Controls", "Features", "Models", "PreviewHandler", "Services", "Shell" }.SelectMany(folder =>
                Directory.EnumerateFiles(Path.Combine(root, folder), "*.cs", SearchOption.AllDirectories)));
        var found = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string file in files)
        {
            string name = Path.GetRelativePath(root, file).Replace('\\', '/');
            string source = File.ReadAllText(file);
            // Generated files, and files where PdfDocument names another type.
            if (Regex.IsMatch(name, "(^|/)(bin|obj)/") || source.Contains("using PdfDocument =", StringComparison.Ordinal)) continue;
            int count = Regex.Count(source, @"\bPdfDocument\.Open\(\s*(?!new [\w.]*PdfDocumentBuilder)(?=\S)");
            if (count > 0) found[name] = count;
        }

        string[] changed = [.. found.Keys.Union(StrictOpens.Keys).Order(StringComparer.Ordinal)
            .Where(name => found.GetValueOrDefault(name) != StrictOpens.GetValueOrDefault(name))
            .Select(name => $"{name} opens strictly {found.GetValueOrDefault(name)} times, and {StrictOpens.GetValueOrDefault(name)} are approved")];
        Assert.True(changed.Length == 0, "See StrictOpens in this test." + Environment.NewLine + string.Join(Environment.NewLine, changed));
    }

    private string Write(byte[] bytes, string name = "in.pdf")
    {
        string path = Path.Combine(_folder, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static int Kept(string path) => Regex.Count(Text(path), "Kept");

    private static string Text(string path)
    {
        var pages = new PdfPageContentReader(PdfDocument.Open(File.ReadAllBytes(path)));
        return string.Join('\n', Enumerable.Range(0, pages.PageCount).Select(page => pages.Read(page).Text));
    }
}
