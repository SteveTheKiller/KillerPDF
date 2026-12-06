using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using KillerPDF.Services;
using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>
/// Hebrew drawn left to right, the way LibreOffice and Word write it, reads in reading order
/// since #545, so a word's first letter is its rightmost glyph. Fix Page Orientation and the
/// text edit origin measure where glyphs were drawn and must use drawing order: reading order
/// turned upright Hebrew pages upside down (BF-A01) and started an edited line about a word to
/// the right of where it was (BF-A02).
/// </summary>
public sealed class RightToLeftDrawnOrderTests
{
    // Bytes A to D show final mem, vav, lamed and shin, so "ABCD" draws the word shalom left to right.
    private const string Shalom = "שלום";

    [Fact]
    public void FixOrientationLeavesAnUprightHebrewPageAlone()
    {
        string file = WriteHebrewPage(lines: 6);
        try
        {
            using var content = PdfContentDocument.Open(file, null);
            List<PdfExtractedWord> words = [.. content.GetPage(1).GetWords()];
            Assert.Equal(6, words.Count);
            Assert.All(words, word => Assert.Equal(Shalom, word.Text));

            // PageArrangementService.UprightFromText, behind the menu and the CLI, votes this way.
            Assert.Equal(0, PageGeometry.UprightFromWords(words));
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void AnEditedHebrewLineStartsAtItsLeftEdge()
    {
        string file = WriteHebrewPage(lines: 1);
        try
        {
            using var content = PdfContentDocument.Open(file, null);
            PdfExtractedWord word = Assert.Single(content.GetPage(1).GetWords());
            Assert.Equal(Shalom, word.Text);

            PdfExtractedLetter? origin = PdfTextEditPlacement.OriginLetter(word);
            Assert.NotNull(origin);
            Assert.Equal(72, origin!.StartBaseLine.X, 3);
            Assert.Equal(700, origin.StartBaseLine.Y, 3);
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void AnEditedLatinLineStillStartsAtItsFirstLetter()
    {
        string file = Path.Combine(Path.GetTempPath(), $"killerpdf-ltr-origin-{Guid.NewGuid():N}.pdf");
        File.WriteAllBytes(file, Pdf("BT /F1 12 Tf 72 700 Td (ABCD) Tj ET", toUnicode: false));
        try
        {
            using var content = PdfContentDocument.Open(file, null);
            PdfExtractedWord word = Assert.Single(content.GetPage(1).GetWords());
            Assert.Equal("ABCD", word.Text);
            Assert.Same(word.Letters[0], PdfTextEditPlacement.OriginLetter(word));
            Assert.Equal(72, word.Letters[0].StartBaseLine.X, 3);
        }
        finally { File.Delete(file); }
    }

    // One Hebrew word per line, each drawn left to right, starting at x 72 and stepping down from y 700.
    private static string WriteHebrewPage(int lines)
    {
        var text = new StringBuilder("BT /F1 12 Tf 72 700 Td");
        for (int line = 0; line < lines; line++)
            text.Append(line == 0 ? " (ABCD) Tj" : " 0 -20 Td (ABCD) Tj");
        text.Append(" ET");
        string file = Path.Combine(Path.GetTempPath(), $"killerpdf-rtl-drawn-{Guid.NewGuid():N}.pdf");
        File.WriteAllBytes(file, Pdf(text.ToString(), toUnicode: true));
        return file;
    }

    private static byte[] Pdf(string content, bool toUnicode)
    {
        const string cmap = "/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n/CMapName /Adobe-Identity-UCS def\n"
            + "/CMapType 2 def\n1 begincodespacerange\n<00> <FF>\nendcodespacerange\n4 beginbfchar\n"
            + "<41> <05DD>\n<42> <05D5>\n<43> <05DC>\n<44> <05E9>\nendbfchar\nendcmap\nend\nend\n";
        string font = "/Type /Font /Subtype /Type1 /BaseFont /Helvetica" + (toUnicode ? " /ToUnicode 5 0 R" : "");
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 << {font} >> >> >> /Contents 4 0 R >>",
            Stream(content)
        };
        if (toUnicode) objects.Add(Stream(cmap));
        var pdf = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        for (int index = 0; index < objects.Count; index++)
        {
            offsets.Add(pdf.Length);
            pdf.Append($"{index + 1} 0 obj\n{objects[index]}\nendobj\n");
        }
        int xref = pdf.Length;
        pdf.Append($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (int offset in offsets) pdf.Append($"{offset:0000000000} 00000 n \n");
        pdf.Append($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    private static string Stream(string content) =>
        $"<< /Length {Encoding.ASCII.GetByteCount(content)} >>\nstream\n{content}\nendstream";
}
