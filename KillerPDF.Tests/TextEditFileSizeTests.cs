using System.IO;
using System.Text;
using KillerPDF.Services;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPDF.Tests;

// Editing text appends a revision to the file with a copy of the page. The copies must not stay in it:
// they made a small PDF many times its size (issue 586) and kept the old words readable.
public sealed class TextEditFileSizeTests
{
    [Fact]
    public void ReplacingManyLinesDoesNotGrowTheFile() => WithDocument(60, path =>
    {
        long before = new FileInfo(path).Length;

        var failed = PdfEngineIntegration.ReplaceTextLines(path, [.. Enumerable.Range(0, 60).Select(line => Edit(line, $"Changed {line}"))]);

        Assert.Empty(failed);
        Assert.True(new FileInfo(path).Length < before * 2, $"{before} bytes became {new FileInfo(path).Length}.");
        string text = new PdfPageContentReader(PdfDocument.Open(File.ReadAllBytes(path))).Read(0).Text;
        Assert.Contains("Changed 0", text);
        Assert.Contains("Changed 59", text);
    });

    [Fact]
    public void EditingOneLineLeavesNoCopyOfTheOldPage() => WithDocument(3, path =>
    {
        PdfEngineIntegration.ReplaceTextLine(path, Edit(1, "Changed"));

        Assert.Equal(1, Revisions(path));
    });

    [Fact]
    public void MovingTextLeavesNoCopyOfTheOldPage() => WithDocument(3, path =>
    {
        PdfContentBounds line = Line(1);
        string text = SourceTextMove.TextIn(new TextRunService().GetPage(path, null, 0)!, line);
        PdfEngineIntegration.MoveText(path, 0, new SourceTextPick(line, text, false), 5, 0);

        Assert.Equal(1, Revisions(path));
    });

    [Fact]
    public void EditingAParagraphLeavesNoCopyOfTheOldPage() => WithDocument(3, path =>
    {
        PdfDocument document = PdfDocument.Open(File.ReadAllBytes(path));
        PdfParagraphCandidate paragraph = PdfParagraphEditor.FindParagraphs(document, 0)[0];
        var font = PdfEngineIntegration.LoadParagraphFont(paragraph, "Changed")!.Value.Font;
        PdfParagraphPlan plan = PdfParagraphEditor.PlanFitted(document, 0, paragraph, 612, 792, "Changed", font,
            paragraph.FontSize, paragraph.Leading, PdfParagraphAlignment.Left);

        File.WriteAllBytes(path, PdfEngineIntegration.ApplyParagraph(document, plan));

        Assert.Equal(1, Revisions(path));
        Assert.Contains("Changed", new PdfPageContentReader(PdfDocument.Open(File.ReadAllBytes(path))).Read(0).Text);
    });

    private static PdfTextLineEdit Edit(int line, string text) =>new(0, Line(line), text);
    private static PdfContentBounds Line(int line) => new(28, 767 - line * 12, 200, 779 - line * 12);

    private static int Revisions(string path) => Encoding.Latin1.GetString(File.ReadAllBytes(path)).Split("%%EOF").Length - 1;

    private static void WithDocument(int lines, Action<string> check)
    {
        var content = new PdfContentStreamBuilder();
        for (int line = 0; line < lines; line++)
            content.BeginText().SetFont(PdfStandardFont.Helvetica, 9).MoveText(30, 770 - line * 12).ShowLatin1Text($"Original {line}").EndText();
        string path = Path.Combine(Path.GetTempPath(), $"kp-textsize-{Guid.NewGuid():N}.pdf");
        try
        {
            File.WriteAllBytes(path, new PdfDocumentBuilder().AddPage(612, 792, content).Build());
            check(path);
        }
        finally { File.Delete(path); }
    }
}
