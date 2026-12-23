using System.IO;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

// Issue 573: the name written on new comments is the account's, one of your own, or none.
public sealed class CommentNameTests
{
    [Theory]
    [InlineData(null, null, "steve", "steve")]
    [InlineData("account", "Reviewer", "steve", "steve")]
    [InlineData("own", "  Reviewer 2 ", "steve", "Reviewer 2")]
    [InlineData("none", "Reviewer", "steve", null)]
    // A name of your own left empty never falls back to the account's: that is the name it was meant to keep out.
    [InlineData("own", "   ", "steve", null)]
    [InlineData("own", null, "steve", null)]
    [InlineData("account", null, "", null)]
    public void TheNameFollowsTheChoice(string? mode, string? own, string account, string? expected) =>
        Assert.Equal(expected, CommentName.Resolve(mode, own, account));

    [Fact]
    public void WithNoNameANoteACommentedHighlightAndAReplyCarryNoAuthorEntry()
    {
        string path = NewPdf();
        try
        {
            PdfEngineIntegration.ApplyCommentEdits(path, Additions(), null);
            Assert.Equal(3, Comments(path).Count);
            Assert.All(Comments(path), comment => Assert.Null(comment.Author));
            Assert.All(Annotations(path), entries => Assert.DoesNotContain("T", entries));

            // The same three with a name do carry it, so the check above can see the entry.
            string named = NewPdf();
            try
            {
                PdfEngineIntegration.ApplyCommentEdits(named, Additions(), "Reviewer");
                Assert.All(Annotations(named), entries => Assert.Contains("T", entries));
            }
            finally { File.Delete(named); }
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void ACommentThatIsThereKeepsItsNameWhenItIsEditedOrAnswered()
    {
        string path = NewPdf();
        try
        {
            PdfEngineIntegration.ApplyCommentEdits(path, [new CommentAddition(0, "First", "c1", null)], "Reviewer");
            PdfCommentInfo first = Assert.Single(Comments(path));
            PdfEngineIntegration.ApplyCommentEdits(path,
                [new CommentTextEdit(first, "Changed"), new CommentAddition(0, "Answer", "c2", "c1")], null);

            PdfCommentThread thread = Assert.Single(PdfEngineIntegration.ReadCommentThreads(path, null));
            Assert.Equal("Changed", thread.Comment.Contents);
            Assert.Equal("Reviewer", thread.Comment.Author);
            Assert.Null(Assert.Single(thread.Replies).Comment.Author);
        }
        finally { File.Delete(path); }
    }

    private static CommentEdit[] Additions() =>
    [
        new CommentAddition(0, "Note", "n1", null, 100, 600),
        new CommentAddition(0, "On the words", "h1", null) { Lines = [new PdfContentBounds(72, 700, 200, 714)] },
        new CommentAddition(0, "Answer", "r1", "n1")
    ];

    private static string NewPdf()
    {
        string path = Path.Combine(Path.GetTempPath(), $"killerpdf-name-{Guid.NewGuid():N}.pdf");
        File.WriteAllBytes(path, new PdfDocumentBuilder().AddBlankPage(612, 792).Build());
        return path;
    }

    private static IReadOnlyList<PdfCommentInfo> Comments(string path) =>
        PdfCommentReader.Read(PdfDocument.Open(File.ReadAllBytes(path)));

    // The keys of every annotation in the file, as written.
    private static List<string[]> Annotations(string path)
    {
        string text = System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(path));
        return [.. System.Text.RegularExpressions.Regex.Matches(text, @"\d+ \d+ obj(.*?)endobj", System.Text.RegularExpressions.RegexOptions.Singleline)
            .Select(match => match.Groups[1].Value)
            .Where(body => System.Text.RegularExpressions.Regex.IsMatch(body, @"/Subtype\s*/(Text|Highlight)\b"))
            .Select(body => System.Text.RegularExpressions.Regex.Matches(body, @"/([A-Za-z]+)").Select(key => key.Groups[1].Value).ToArray())];
    }
}
