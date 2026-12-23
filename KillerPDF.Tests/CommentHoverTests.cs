using System.IO;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

// Issue 573: hovering a commented highlight, or a comment's note on the page, shows what the comment says.
public sealed class CommentHoverTests
{
    private static IReadOnlyList<PdfCommentThread> Saved(params CommentEdit[] edits)
    {
        string path = Path.Combine(Path.GetTempPath(), $"killerpdf-hover-{Guid.NewGuid():N}.pdf");
        try
        {
            File.WriteAllBytes(path, new PdfDocumentBuilder().AddBlankPage(612, 792).AddBlankPage(612, 792).Build());
            PdfEngineIntegration.ApplyCommentEdits(path, edits, "Reviewer");
            return PdfEngineIntegration.ReadCommentThreads(path, null);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void AHighlightShowsItsAuthorItsTextAndItsReplies()
    {
        var threads = Saved(
            new CommentAddition(0, "Is this still right?", "c1", null) { Lines = [new PdfContentBounds(72, 700, 200, 714)] },
            new CommentAddition(0, "Yes, checked.", "c2", "c1"));
        PdfCommentThread thread = Assert.Single(threads);
        Assert.Equal("Reviewer\nIs this still right?\n\nReviewer: Yes, checked.", CommentHover.Text(threads, thread.Comment));
    }

    [Fact]
    public void AReplyUnderThePointerShowsTheWholeComment()
    {
        var threads = Saved(
            new CommentAddition(0, "Note on the page", "n1", null, 100, 600),
            new CommentAddition(0, "Answer", "n2", "n1"));
        PdfCommentInfo reply = Assert.Single(Assert.Single(threads).Replies).Comment;
        Assert.Equal("Reviewer\nNote on the page\n\nReviewer: Answer", CommentHover.Text(threads, reply));
    }

    [Fact]
    public void AnotherPartOfACommentOverAPageBreakShowsTheSameComment()
    {
        var threads = Saved(CommentTarget.Comment(
        [
            new CommentTarget(0, [new PdfContentBounds(72, 60, 200, 74)], new PdfRgbColor(1, 1, 0), 0.35),
            new CommentTarget(1, [new PdfContentBounds(72, 720, 200, 734)], new PdfRgbColor(1, 1, 0), 0.35)
        ], "Runs over the break", "killerpdf-0123456789abcdef0123456789abcdef").ToArray());
        PdfCommentInfo second = threads.Single(t => t.Comment.PageIndex == 1).Comment;
        Assert.Equal("Reviewer\nRuns over the break", CommentHover.Text(threads, second));
    }

    [Fact]
    public void ACommentWithNoAuthorShowsItsTextAlone()
    {
        var note = new PdfCommentInfo { PageIndex = 0, AnnotationIndex = 0, Subtype = "Text", Contents = "  Plain note \r\n second line " };
        Assert.Equal("Plain note\nsecond line", CommentHover.Text([new PdfCommentThread(note, [])], note));
    }

    [Fact]
    public void RepliesWithNoAuthorAreToldApart()
    {
        static PdfCommentInfo Note(int index, string text, string? author = null) =>
            new() { PageIndex = 0, AnnotationIndex = index, Subtype = "Text", Contents = text, Author = author };
        var thread = new PdfCommentThread(Note(0, "Question"),
            [new(Note(1, "First answer"), []), new(Note(2, "Second answer"), []), new(Note(3, "Third", "Reviewer"), [])]);
        Assert.Equal("Question\n\nFirst answer\n\nSecond answer\nReviewer: Third", CommentHover.Text([thread], thread.Comment));
    }

    [Fact]
    public void ACommentWithNothingToSayShowsNoTip()
    {
        var empty = new PdfCommentInfo { PageIndex = 0, AnnotationIndex = 0, Subtype = "Highlight", Contents = " ", Author = "Reviewer" };
        Assert.Null(CommentHover.Text([new PdfCommentThread(empty, [])], empty));
    }
}
