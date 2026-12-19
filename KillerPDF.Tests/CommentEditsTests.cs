using System.IO;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

public sealed class CommentEditsTests
{
    // Issue 573: a comment on selected words is a highlight over them that carries the text.
    [Fact]
    public void ACommentOnSelectedTextIsAHighlightOverThoseLinesThatTakesRepliesAndEdits()
    {
        string path = Path.Combine(Path.GetTempPath(), $"killerpdf-comments-{Guid.NewGuid():N}.pdf");
        try
        {
            File.WriteAllBytes(path, new PdfDocumentBuilder().AddBlankPage(612, 792).Build());

            PdfEngineIntegration.ApplyCommentEdits(path,
            [
                new CommentAddition(0, "Is this still right?", "c1", null)
                {
                    Lines = [new PdfContentBounds(72, 700, 200, 714), new PdfContentBounds(60, 684, 120, 698)]
                },
                new CommentAddition(0, "Yes", "c2", "c1")
            ], "Reviewer");

            PdfCommentThread thread = Assert.Single(PdfEngineIntegration.ReadCommentThreads(path, null));
            Assert.Equal("Highlight", thread.Comment.Subtype);
            Assert.Equal("Is this still right?", thread.Comment.Contents);
            Assert.Equal("Reviewer", thread.Comment.Author);
            PdfContentBounds area = Assert.IsType<PdfContentBounds>(thread.Comment.Bounds);
            Assert.InRange(area.Left, 55, 60);
            Assert.InRange(area.Right, 200, 205);
            Assert.InRange(area.Bottom, 679, 684);
            Assert.InRange(area.Top, 714, 719);
            Assert.Equal("Yes", Assert.Single(thread.Replies).Comment.Contents);

            PdfEngineIntegration.ApplyCommentEdits(path, [new CommentTextEdit(thread.Comment, "Checked")], "Reviewer");
            thread = Assert.Single(PdfEngineIntegration.ReadCommentThreads(path, null));
            Assert.Equal("Highlight", thread.Comment.Subtype);
            Assert.Equal("Checked", thread.Comment.Contents);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    // Text that runs over a page break leaves a highlight on each page, and every one can be found and removed.
    [Fact]
    public void ACommentOnTextOverAPageBreakLeavesNothingBehindWhenRemoved()
    {
        string path = Path.Combine(Path.GetTempPath(), $"killerpdf-comments-{Guid.NewGuid():N}.pdf");
        try
        {
            File.WriteAllBytes(path, new PdfDocumentBuilder().AddBlankPage(612, 792).AddBlankPage(612, 792).Build());
            var yellow = new PdfRgbColor(1, 1, 0);

            PdfEngineIntegration.ApplyCommentEdits(path,
            [
                .. CommentTarget.Comment(
                [
                    new CommentTarget(0, [new PdfContentBounds(72, 60, 200, 74)], yellow, 0.35),
                    new CommentTarget(1, [new PdfContentBounds(72, 700, 200, 714)], yellow, 0.35)
                ], "Is this still right?", "c1"),
                new CommentAddition(0, "Yes", "c2", "c1")
            ], "Reviewer");

            IReadOnlyList<PdfCommentThread> threads = PdfEngineIntegration.ReadCommentThreads(path, null);
            Assert.Equal([0, 1], threads.Select(thread => thread.Comment.PageIndex).Order());
            Assert.All(threads, thread => Assert.Equal("Highlight", thread.Comment.Subtype));
            Assert.All(threads, thread => Assert.Equal("Is this still right?", thread.Comment.Contents));
            Assert.Equal("Yes", Assert.Single(threads.Single(thread => thread.Comment.PageIndex == 0).Replies).Comment.Contents);

            PdfEngineIntegration.ApplyCommentEdits(path, [.. threads.SelectMany(thread =>
                thread.Replies.Select(reply => reply.Comment).Append(thread.Comment)).Select(comment => new CommentRemoval(comment))], null);
            Assert.Empty(PdfCommentReader.Read(PdfDocument.Open(File.ReadAllBytes(path)), includeMarkupWithoutText: true));
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    // Both highlights are one comment: it is listed once, and an edit or a delete reaches every page.
    [Fact]
    public void ACommentOverAPageBreakIsReadEditedAndRemovedAsOne()
    {
        string path = OverAPageBreak(out string name);
        try
        {
            PdfEngineIntegration.ApplyCommentEdits(path,
            [
                new CommentAddition(0, "From the first page", NewName(), name),
                new CommentAddition(1, "From the second page", NewName(), name + "-2"),
                new CommentAddition(1, "Another comment", NewName(), null)
            ], "Reviewer");

            IReadOnlyList<CommentParts> comments = CommentParts.Join(PdfEngineIntegration.ReadCommentThreads(path, null));
            Assert.Equal(2, comments.Count);
            CommentParts joined = Assert.Single(comments, comment => comment.Parts.Count == 2);
            Assert.Equal([0, 1], joined.Parts.Select(part => part.PageIndex));
            Assert.Equal(name, joined.Thread.Comment.Name);
            Assert.Equal(["From the first page", "From the second page"],
                joined.Thread.Replies.Select(reply => reply.Comment.Contents));

            PdfEngineIntegration.ApplyCommentEdits(path,
                [.. joined.Parts.Select(part => new CommentTextEdit(part, "Checked"))], null);
            joined = Assert.Single(CommentParts.Join(PdfEngineIntegration.ReadCommentThreads(path, null)),
                comment => comment.Parts.Count == 2);
            Assert.All(joined.Parts, part => Assert.Equal("Checked", part.Contents));

            // Deleted from its second page, as a right-click there does.
            PdfEngineIntegration.ApplyCommentEdits(path,
                CommentRemoval.Whole(PdfEngineIntegration.ReadCommentThreads(path, null), joined.Parts[1]), null);
            PdfCommentInfo left = Assert.Single(PdfCommentReader.Read(
                PdfDocument.Open(File.ReadAllBytes(path)), includeMarkupWithoutText: true));
            Assert.Equal("Another comment", left.Contents);
        }
        finally { File.Delete(path); }
    }

    // A reply is deleted alone, and the comment it answers stays on both pages.
    [Fact]
    public void AReplyToACommentOverAPageBreakIsDeletedAlone()
    {
        string path = OverAPageBreak(out string name);
        try
        {
            PdfEngineIntegration.ApplyCommentEdits(path, [new CommentAddition(1, "Yes", NewName(), name + "-2")], null);
            IReadOnlyList<PdfCommentThread> threads = PdfEngineIntegration.ReadCommentThreads(path, null);
            PdfCommentInfo reply = Assert.Single(Assert.Single(CommentParts.Join(threads)).Thread.Replies).Comment;

            PdfEngineIntegration.ApplyCommentEdits(path, CommentRemoval.Whole(threads, reply), null);

            CommentParts comment = Assert.Single(CommentParts.Join(PdfEngineIntegration.ReadCommentThreads(path, null)));
            Assert.Equal(2, comment.Parts.Count);
            Assert.Empty(comment.Thread.Replies);
        }
        finally { File.Delete(path); }
    }

    // A part changed in another app says something else now, so neither text may overwrite the other.
    [Fact]
    public void PartsThatSayDifferentThingsStayApart()
    {
        string path = OverAPageBreak(out _);
        try
        {
            PdfCommentInfo second = PdfEngineIntegration.ReadCommentThreads(path, null)
                .Single(thread => thread.Comment.PageIndex == 1).Comment;
            PdfEngineIntegration.ApplyCommentEdits(path, [new CommentTextEdit(second, "Changed elsewhere")], null);

            IReadOnlyList<PdfCommentThread> threads = PdfEngineIntegration.ReadCommentThreads(path, null);
            Assert.Equal(2, CommentParts.Join(threads).Count);
            Assert.All(CommentParts.Join(threads), comment => Assert.Single(comment.Parts));
            Assert.Single(CommentRemoval.Whole(threads, threads[0].Comment));
        }
        finally { File.Delete(path); }
    }

    // A duplicated page carries a second copy of its part, which no longer says which one belongs.
    [Fact]
    public void ADuplicatedPartStaysApart()
    {
        PdfCommentInfo Part(int page, string name) => new()
        {
            PageIndex = page, AnnotationIndex = 0, ObjectNumber = 10 + page, Subtype = "Highlight", Name = name, Contents = "Same"
        };
        string name = NewName();

        Assert.Equal(3, CommentParts.Join([.. new[] { Part(0, name), Part(1, name + "-2"), Part(2, name + "-2") }
            .Select(part => new PdfCommentThread(part, []))]).Count);
        Assert.Equal(2, CommentParts.Join([.. new[] { Part(0, name), Part(0, name + "-2") }
            .Select(part => new PdfCommentThread(part, []))]).Count);
        Assert.Equal(2, CommentParts.Join([.. new[] { Part(0, "review"), Part(1, "review-2") }
            .Select(part => new PdfCommentThread(part, []))]).Count);
    }

    private static string NewName() => "killerpdf-" + Guid.NewGuid().ToString("N");

    private static string OverAPageBreak(out string name)
    {
        string path = Path.Combine(Path.GetTempPath(), $"killerpdf-comments-{Guid.NewGuid():N}.pdf");
        File.WriteAllBytes(path, new PdfDocumentBuilder().AddBlankPage(612, 792).AddBlankPage(612, 792).Build());
        var yellow = new PdfRgbColor(1, 1, 0);
        name = NewName();
        PdfEngineIntegration.ApplyCommentEdits(path, [.. CommentTarget.Comment(
        [
            new CommentTarget(0, [new PdfContentBounds(72, 60, 200, 74)], yellow, 0.35),
            new CommentTarget(1, [new PdfContentBounds(72, 700, 200, 714)], yellow, 0.35)
        ], "Is this still right?", name)], "Reviewer");
        return path;
    }

    [Fact]
    public void ApplyCommentEdits_AddsRepliesEditsTextAndRemovesThreads()
    {
        string path = Path.Combine(Path.GetTempPath(), $"killerpdf-comments-{Guid.NewGuid():N}.pdf");
        try
        {
            File.WriteAllBytes(path, new PdfDocumentBuilder().AddBlankPage(612, 792).AddBlankPage(612, 792).Build());

            PdfEngineIntegration.ApplyCommentEdits(path,
            [
                new CommentAddition(1, "Check this total", "c1", null),
                new CommentAddition(1, "Fixed in the next draft", "c2", "c1", 100, 700),
                new CommentAddition(0, "Cover page note", "c3", null)
            ], "Reviewer");

            IReadOnlyList<PdfCommentThread> threads = PdfEngineIntegration.ReadCommentThreads(path, null);
            Assert.Equal(2, threads.Count);
            PdfCommentThread total = Assert.Single(threads, thread => thread.Comment.Name == "c1");
            Assert.Equal(1, total.Comment.PageIndex);
            Assert.Equal("Reviewer", total.Comment.Author);
            PdfCommentThread reply = Assert.Single(total.Replies);
            Assert.Equal("Fixed in the next draft", reply.Comment.Contents);

            PdfCommentThread cover = Assert.Single(threads, thread => thread.Comment.Name == "c3");
            PdfEngineIntegration.ApplyCommentEdits(path,
            [
                new CommentTextEdit(total.Comment, "Check this total again"),
                new CommentRemoval(cover.Comment)
            ], "Reviewer");

            threads = PdfEngineIntegration.ReadCommentThreads(path, null);
            total = Assert.Single(threads);
            Assert.Equal("Check this total again", total.Comment.Contents);
            Assert.Single(total.Replies);

            PdfEngineIntegration.ApplyCommentEdits(path,
            [
                new CommentRemoval(total.Comment),
                new CommentRemoval(total.Replies[0].Comment)
            ], null);
            Assert.Empty(PdfEngineIntegration.ReadCommentThreads(path, null));
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}
