using System.Text;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;
using KillerPdf.Engine.Security;
using KillerPdf.Engine.Signing;
using KillerPdf.Engine.Writing;
using Xunit;

namespace KillerPdf.Engine.Tests.Writing;

/// <summary>An edit that took something out ends in one revision. One that only added something keeps its bytes.</summary>
public sealed class PdfFinishEditTests
{
    public static TheoryData<string> Removals => ["page", "field", "bookmark", "attachment", "comment", "choice", "value"];

    [Theory]
    [MemberData(nameof(Removals))]
    public void AnEditThatRemovedSomethingEndsInOneRevision(string kind)
    {
        byte[] before = Full();
        byte[] after = Remove(before, kind, null);
        Assert.Equal(2, Revisions(after));

        Assert.Equal(PdfRemovalOutcome.Gone, PdfRevisionConsolidation.FinishEdit(before, after, null, out byte[] finished));

        Assert.Equal(1, Revisions(finished));
        Assert.NotEmpty(PdfPageInformation.Read(PdfDocument.Open(finished)));
    }

    [Theory]
    [MemberData(nameof(Removals))]
    public void AProtectedFileEndsInOneRevisionAndStaysProtected(string kind)
    {
        byte[] before = PdfDocumentEncryptionWriter.EncryptWithPasswords(PdfDocument.Open(Full()),
            new PdfPasswordEncryptionOptions { UserPassword = "user", OwnerPassword = "owner" });

        Assert.Equal(PdfRemovalOutcome.Gone, PdfRevisionConsolidation.FinishEdit(before, Remove(before, kind, "owner"), "owner", out byte[] finished));

        Assert.Equal(1, Revisions(finished));
        Assert.True(PdfDocument.Open(finished, "owner").IsEncrypted);
    }

    [Theory]
    [InlineData("turn")]
    [InlineData("move")]
    [InlineData("note")]
    [InlineData("add bookmark")]
    [InlineData("rebuild bookmarks")]
    [InlineData("add attachment")]
    [InlineData("fill a blank")]
    [InlineData("blank page")]
    public void AnEditThatRemovedNothingKeepsItsBytes(string kind)
    {
        byte[] before = Full();
        PdfDocument document = PdfDocument.Open(before);
        byte[] after = kind switch
        {
            "turn" => new PdfIncrementalPageEditor(document).SetRotation(0, 90).Build(),
            "move" => new PdfIncrementalPageEditor(document).MovePage(0, 1).Build(),
            "note" => new PdfIncrementalAnnotationEditor(document).AddTextNote(0, 50, 50, "New").Build(),
            "add bookmark" => new PdfIncrementalPageEditor(document).AddBookmark("New", 1).Build(),
            "rebuild bookmarks" => new PdfIncrementalPageEditor(document).ClearBookmarks().AddBookmark("Second", 1).AddBookmark("First", 0).Build(),
            "add attachment" => new PdfIncrementalPageEditor(document).AddAttachment("new.txt", "new"u8.ToArray()).Build(),
            "fill a blank" => new PdfIncrementalPageEditor(document).SetTextFieldValue("blank", "Now filled").Build(),
            _ => new PdfIncrementalPageEditor(document).InsertBlankPage(1, 200, 200).Build(),
        };

        Assert.Equal(PdfRemovalOutcome.NothingRemoved, PdfRevisionConsolidation.FinishEdit(before, after, null, out byte[] finished));

        Assert.Same(after, finished);
    }

    // Bookmarks, links and the document's form all lead to a page, and each would keep it in the file.
    [Fact]
    public void ADeletedPageLeavesThoughABookmarkALinkAndTheFormLeadToIt()
    {
        byte[] pages = new PdfDocumentBuilder().AddPage(200, 200, "BT /F1 12 Tf (KEEPPAGE) Tj ET"u8.ToArray())
            .AddPage(200, 200, "BT /F1 12 Tf (GONEPAGE) Tj ET"u8.ToArray()).Build();
        byte[] linked = new PdfIncrementalAnnotationEditor(PdfDocument.Open(pages)).AddPageLink(0, 10, 10, 50, 20, 1).Build();
        byte[] before = PdfRevisionConsolidation.Consolidate(new PdfIncrementalPageEditor(PdfDocument.Open(linked))
            .AddTextField(0, "kept", 20, 100, 100, 20, "KEEPVALUE").AddTextField(1, "gone", 20, 100, 100, 20, "GONEVALUE")
            .AddBookmark("Second", 1).Build());
        byte[] after = new PdfIncrementalPageEditor(PdfDocument.Open(before)).RemovePage(1).Build();

        Assert.Equal(PdfRemovalOutcome.Gone, PdfRevisionConsolidation.FinishEdit(before, after, null, out byte[] finished));

        string text = Encoding.Latin1.GetString(finished);
        Assert.Contains("KEEPPAGE", text);
        Assert.DoesNotContain("GONEPAGE", text);
        PdfDocument document = PdfDocument.Open(finished);
        Assert.Contains("KEEPVALUE", text);
        Assert.DoesNotContain("GONEVALUE", text);
        Assert.Null(Assert.Single(PdfBookmarkReader.Read(document)).DestinationPageIndex);
        Assert.Single(PdfPageInformation.Read(document));
    }

    [Fact]
    public void ASignedFileKeepsItsBytesAndSaysSo()
    {
        byte[] before = PdfDetachedSignatureWriter.Sign(PdfDocument.Open(Full()),
            _ => [0x30, 0x00], new PdfSignatureOptions { ReservedSignatureSize = 16 });
        byte[] after = Remove(before, "bookmark", null);

        Assert.Equal(PdfRemovalOutcome.StillInside, PdfRevisionConsolidation.FinishEdit(before, after, null, out byte[] finished));

        Assert.True(finished.AsSpan(0, before.Length).SequenceEqual(before));
    }

    [Fact]
    public void APackedFileThatSaysItIsOlderDoesNotGrow()
    {
        var builder = new PdfDocumentBuilder();
        for (int page = 0; page < 200; page++) builder.AddPage(200, 200, "0 0 9 9 re f"u8.ToArray());
        byte[] packed = PdfDocumentWriter.Write(PdfDocument.Open(builder.Build()), new PdfDocumentWriteOptions
        {
            CrossReferenceFormat = PdfCrossReferenceFormat.Stream, UseObjectStreams = true, CompressStructuralStreams = true
        });
        "%PDF-1.4"u8.CopyTo(packed);
        byte[] after = new PdfIncrementalPageEditor(PdfDocument.Open(packed)).RemovePage(1).Build();

        PdfRevisionConsolidation.FinishEdit(packed, after, null, out byte[] finished);

        Assert.Equal(1, Revisions(finished));
        Assert.True(finished.Length <= packed.Length, $"{packed.Length} bytes became {finished.Length}.");
    }

    private static byte[] Full()
    {
        byte[] pages = new PdfDocumentBuilder()
            .AddPage(200, 200, "BT /F1 12 Tf (one) Tj ET"u8.ToArray()).AddPage(200, 200, "BT /F1 12 Tf (two) Tj ET"u8.ToArray()).Build();
        byte[] noted = new PdfIncrementalAnnotationEditor(PdfDocument.Open(pages)).AddTextNote(0, 20, 20, "A comment").Build();
        byte[] full = new PdfIncrementalPageEditor(PdfDocument.Open(noted))
            .AddTextField(0, "name", 20, 100, 100, 20, "Filled").AddTextField(0, "blank", 20, 130, 100, 20)
            .AddCheckBox(0, "box", 20, 160, 20, 20, isChecked: true)
            .AddBookmark("First", 0).AddBookmark("Second", 1).AddAttachment("a.txt", "attached"u8.ToArray()).Build();
        return PdfRevisionConsolidation.Consolidate(full);
    }

    private static byte[] Remove(byte[] before, string kind, string? password)
    {
        PdfDocument document = password is null ? PdfDocument.Open(before) : PdfDocument.Open(before, password);
        var pages = new PdfIncrementalPageEditor(document);
        switch (kind)
        {
            case "page": return pages.RemovePage(1).Build();
            case "field": return pages.RemoveFormField("name").Build();
            case "bookmark": return pages.ClearBookmarks().AddBookmark("Second", 1).Build();
            case "attachment": return pages.RemoveAttachment("a.txt").Build();
            case "comment":
                PdfCommentInfo comment = PdfCommentReader.Read(document)[0];
                return new PdfIncrementalAnnotationEditor(document).RemoveAnnotationAt(comment.PageIndex, comment.AnnotationIndex).Build();
            case "choice": return pages.SetCheckBoxValue("box", false).Build();
            default: return pages.SetTextFieldValue("name", "Changed").Build();
        }
    }

    private static int Revisions(byte[] data) => Encoding.Latin1.GetString(data).Split("%%EOF").Length - 1;
}
