using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using KillerPDF.Services;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Objects;
using Xunit;

namespace KillerPDF.Tests;

// Issue 576: a page that can only be redacted as an image asked with the same guess every time. The question now
// names what the engine found.
public sealed class RasterReasonsTests
{
    private static readonly PdfContentBounds Mark = new(300, 300, 400, 500);

    // One the engine adds later must not come out blank or as its code.
    [Fact]
    public void EveryReasonTheEngineGivesHasItsOwnWords()
    {
        string engine = string.Concat(new[] { "PdfContentRedaction.cs", "PdfContentRedaction.Survivors.cs" }
            .Select(file => ShellSource.Read("engine", "KillerPdf.Engine", "Documents", file)));
        string[] codes = [.. Regex.Matches(engine, "Reasons\\.Add\\(\"(\\w+)\"\\)").Select(match => match.Groups[1].Value)
            .Append("SharedContent").Distinct().Where(code => code != "RedactionCover")];   // only the check of a finished file gives that one

        Assert.True(codes.Length >= 9);
        Assert.All(codes, code => Assert.True(RasterReasons.Knows(code), code));
        Assert.Equal(["Str_RasterWhy_Page"], RasterReasons.Keys([Page(0, "SomethingNew")]));
    }

    [Theory]
    [InlineData("4 w 280 380 m 300 400 320 400 420 380 c S", "Str_RasterWhy_Drawing")]
    [InlineData("/Sh1 sh", "Str_RasterWhy_Gradient")]
    [InlineData("q 200 0 0 200 250 350 cm BI /W 1 /H 1 /CS /G /BPC 8 ID x EI Q", "Str_RasterWhy_Picture")]
    [InlineData("BT /Missing 12 Tf 72 700 Td (Elsewhere) Tj ET", "Str_RasterWhy_Text")]
    [InlineData("/Soft gs", "Str_RasterWhy_Transparency")]
    [InlineData("/Loop Do", "Str_RasterWhy_Page")]
    [InlineData("/Sh1 sh 4 w 280 380 m 300 400 320 400 420 380 c S", "Str_RasterWhy_Gradient Str_RasterWhy_Drawing")]
    public void ThePageSaysWhatIsInTheWay(string content, string keys)
    {
        var plan = PdfEngineIntegration.AnalyzeRedaction(PdfDocument.Open(Pdf(content)), [new PdfRedactionRegion(0, Mark)]);

        Assert.Equal(keys.Split(' '), RasterReasons.Keys(RasterReasons.Pages(plan)));
    }

    [Fact]
    public void SeveralReasonsAreAListAndOneIsJustASentence()
    {
        static string Loc(string key) => key;

        Assert.Equal("Str_RasterWhy_Drawing", RasterReasons.Lines([Page(0, "Vector")], Loc));
        Assert.Equal("• Str_RasterWhy_Gradient\n• Str_RasterWhy_Drawing", RasterReasons.Lines([Page(0, "Vector", "Shading"), Page(3, "Vector")], Loc));
        Assert.Equal("Str_RasterWhy_Text", RasterReasons.Lines([Page(0, "UndecodableText", "UnreadableFont")], Loc));
    }

    // The save can leave a page needing an image that the plan did not ask about (#499). That question names it too.
    [Fact]
    public void ThePageFoundOnlyAfterTheSaveSaysItAsWell()
    {
        string path = Path.Combine(Path.GetTempPath(), "killerpdf-why-" + Guid.NewGuid().ToString("N") + ".pdf");
        try
        {
            File.WriteAllBytes(path, Pdf("/Sh1 sh"));
            IReadOnlyList<PdfRedactionPageAnalysis> asked = [];
            Assert.Throws<OperationCanceledException>(() => PdfEngineIntegration.ApplyRedaction(path,
                [new PdfRedactionRegion(0, Mark)], [], pages => { asked = pages; return false; }));

            Assert.Equal(["Str_RasterWhy_Gradient"], RasterReasons.Keys(asked));
        }
        finally { File.Delete(path); }
    }

    // The command line has no language files, so its words are kept beside the keys.
    [Fact]
    public void TheCommandLineSaysTheSameAsTheEnglishApp()
    {
        Dictionary<string, string> english = Texts("en-US");
        Assert.All(RasterReasons.English, reason => Assert.Equal(english[reason.Key], reason.Value));

        Assert.Equal($"  Page 4: {english["Str_RasterWhy_Gradient"]} {english["Str_RasterWhy_Drawing"]}",
            RasterReasons.EnglishLines([Page(3, "Vector", "Shading")]));
    }

    [Fact]
    public void EveryLanguageHasTheQuestionAndItsReasons()
    {
        string[] files = Directory.GetFiles(Path.Combine(ShellSource.Root(),"Strings"), "*.xaml");
        Assert.Equal(28, files.Length);
        Dictionary<string, string> english = Texts("en-US");
        foreach (string file in files)
        {
            string language = Path.GetFileNameWithoutExtension(file);
            Dictionary<string, string> texts = Texts(language);
            foreach (string key in RasterReasons.English.Keys)
            {
                Assert.True(texts.TryGetValue(key, out string? text) && text.Trim().Length > 0, language + " " + key);
                if (language != "en-US") Assert.NotEqual(english[key], text);
            }
            foreach (string key in new[] { "Str_Redact_RasterPrompt", "Str_Stamp_ClearRasterPrompt" })
            {
                string[] parts = texts[key].ReplaceLineEndings("\n").Split("\n\n");
                Assert.True(parts.Length == 3 && parts[0].Contains("{0}") && parts[1] == "{1}", language + " " + key);
            }
        }
    }

    private static Dictionary<string, string> Texts(string language)
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        return XDocument.Load(Path.Combine(ShellSource.Root(),"Strings", language + ".xaml")).Descendants()
            .Where(item => item.Attribute(x + "Key") is not null)
            .GroupBy(item => (string?)item.Attribute(x + "Key") ?? "").ToDictionary(group => group.Key, group => group.Last().Value);
    }

    private static PdfRedactionPageAnalysis Page(int index, params string[] reasons) =>
        new(index, PdfRedactionPageMethod.Raster, reasons, 0, 0, 0, 0);

    private static byte[] Pdf(string content)
    {
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << /Shading << /Sh1 5 0 R >>"
                + " /ExtGState << /Soft << /SMask << /S /Luminosity /G 6 0 R >> >> >> /XObject << /Loop 7 0 R >> >> >>",
            Stream("", content),
            "<< /ShadingType 2 /ColorSpace /DeviceGray /Coords [0 0 612 0] /Function << /FunctionType 2 /Domain [0 1] /C0 [0] /C1 [1] /N 1 >> >>",
            Stream("/Type /XObject /Subtype /Form /BBox [250 250 450 550] /Group << /S /Transparency /CS /DeviceGray >>", "1 g 250 250 200 300 re f"),
            Stream("/Type /XObject /Subtype /Form /BBox [0 0 612 792] /Resources << /XObject << /Loop 7 0 R >> >>", "/Loop Do"),
        ];
        var pdf = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        for (int index = 0; index < objects.Length; index++)
        {
            offsets.Add(pdf.Length);
            pdf.Append($"{index + 1} 0 obj\n{objects[index]}\nendobj\n");
        }
        int xref = pdf.Length;
        pdf.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (int offset in offsets) pdf.Append($"{offset:0000000000} 00000 n \n");
        pdf.Append($"trailer << /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(pdf.ToString());

        static string Stream(string entries, string text) => $"<< {entries} /Length {text.Length} >>\nstream\n{text}\nendstream";
    }
}
