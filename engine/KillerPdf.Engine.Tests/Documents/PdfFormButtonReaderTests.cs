using System.Globalization;
using System.Text;
using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPdf.Engine.Tests.Documents;

public sealed class PdfFormButtonReaderTests
{
    // Objects 1 to 4 are the catalog, the page tree and two pages. The button is object 5, the only
    // annotation of the first page. Text fields "name", "address.street" and "address.city" follow, with
    // a check box, a signature field and the button itself, which no reset may touch.
    private static PdfDocument Form(string action)
    {
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [5 0 R 6 0 R 7 0 R 10 0 R 11 0 R] >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Annots [5 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] >>",
            "<< /Type /Annot /Subtype /Widget /FT /Btn /Ff 65536 /T (go) /Rect [10 10 60 30] " + action + " >>",
            "<< /FT /Tx /T (name) >>",
            "<< /FT /Tx /T (address) /Kids [8 0 R 9 0 R] >>",
            "<< /Parent 7 0 R /T (street) >>",
            "<< /Parent 7 0 R /T (city) >>",
            "<< /FT /Btn /T (agree) >>",
            "<< /FT /Sig /T (signed) >>",
            "<< /S /JavaScript /JS (app.alert\\(1\\)) >>",
        ];
        var file = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        for (int i = 0; i < objects.Length; i++)
        {
            offsets.Add(file.Length);
            file.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        int xref = file.Length;
        file.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (int offset in offsets) file.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        file.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return PdfDocument.Open(Encoding.Latin1.GetBytes(file.ToString()));
    }

    private static IReadOnlyList<PdfFormButtonStep> Steps(string action) =>
        new PdfLinkReader(Form(action)).ReadButtonSteps(0, 0);

    [Fact]
    public void AnAddressIsReadAsItIsWritten()
    {
        PdfFormButtonStep step = Assert.Single(Steps("/A << /S /URI /URI (https://example.test/a) >>"));
        Assert.Equal(PdfFormButtonStepKind.OpenUri, step.Kind);
        Assert.Equal("https://example.test/a", step.Uri);
    }

    [Theory]
    [InlineData("/A << /S /GoTo /D [4 0 R /Fit] >>", PdfFormButtonStepKind.GoToPage, 1)]
    [InlineData("/A << /S /Named /N /NextPage >>", PdfFormButtonStepKind.NextPage, null)]
    [InlineData("/A << /S /Named /N /PrevPage >>", PdfFormButtonStepKind.PreviousPage, null)]
    [InlineData("/A << /S /Named /N /FirstPage >>", PdfFormButtonStepKind.FirstPage, null)]
    [InlineData("/A << /S /Named /N /LastPage >>", PdfFormButtonStepKind.LastPage, null)]
    [InlineData("/AA << /U << /S /Named /N /LastPage >> >>", PdfFormButtonStepKind.LastPage, null)]
    [InlineData("/AA << /D << /S /Named /N /LastPage >> >>", PdfFormButtonStepKind.LastPage, null)]
    public void PagesAreFound(string action, PdfFormButtonStepKind kind, int? page)
    {
        PdfFormButtonStep step = Assert.Single(Steps(action));
        Assert.Equal(kind, step.Kind);
        Assert.Equal(page, step.PageIndex);
    }

    [Theory]
    [InlineData("/A << /S /ResetForm >>", "name address.street address.city agree")]
    [InlineData("/A << /S /ResetForm /Fields [(name)] >>", "name")]
    // A name stands for everything under it, and a field can be named by its object.
    [InlineData("/A << /S /ResetForm /Fields [(address)] >>", "address.street address.city")]
    [InlineData("/A << /S /ResetForm /Fields [9 0 R 10 0 R] >>", "address.city agree")]
    [InlineData("/A << /S /ResetForm /Fields [(address)] /Flags 1 >>", "name agree")]
    [InlineData("/A << /S /ResetForm /Fields [(addr)] >>", "")]
    public void AResetNamesTheFieldsItClears(string action, string fields)
    {
        PdfFormButtonStep step = Assert.Single(Steps(action));
        Assert.Equal(PdfFormButtonStepKind.ResetForm, step.Kind);
        Assert.Equal(fields.Split(' ', StringSplitOptions.RemoveEmptyEntries), step.Fields);
    }

    [Theory]
    [InlineData("/A 12 0 R", "JavaScript")]
    [InlineData("/A << /S /SubmitForm /F (https://example.test) >>", "SubmitForm")]
    [InlineData("/A << /S /ImportData /F (data.fdf) >>", "ImportData")]
    [InlineData("/A << /S /Launch /F (cmd.exe) >>", "Launch")]
    [InlineData("/A << /S /Named /N /Print >>", "Named")]
    [InlineData("/A << /S /Hide /T (name) >>", "Hide")]
    [InlineData("/A << /S /GoTo /D (nowhere) >>", "GoTo")]
    [InlineData("/A << /S /URI >>", "URI")]
    public void WhatIsNotSupportedIsNamedAndNothingElse(string action, string type)
    {
        PdfFormButtonStep step = Assert.Single(Steps(action));
        Assert.Equal(PdfFormButtonStepKind.Unsupported, step.Kind);
        Assert.Equal(type, step.ActionType);
        Assert.Null(step.Uri);
    }

    [Fact]
    public void AChainIsReadInItsOrderWithEverythingInIt()
    {
        Assert.Equal([PdfFormButtonStepKind.ResetForm, PdfFormButtonStepKind.FirstPage, PdfFormButtonStepKind.Unsupported],
            Steps("/A << /S /ResetForm /Next [<< /S /Named /N /FirstPage >> 12 0 R] >>").Select(s => s.Kind));
    }

    // Only a press may act. What a file asks for when the pointer comes near or the page opens is not read.
    [Theory]
    [InlineData("")]
    [InlineData("/AA << /E 12 0 R /X 12 0 R /Fo 12 0 R /Bl 12 0 R /PO 12 0 R /PV 12 0 R >>")]
    public void WithoutAPressThereIsNothingToDo(string action) => Assert.Empty(Steps(action));

    [Theory]
    [InlineData("/MK << /CA (Clear the form) >>", "Clear the form")]
    [InlineData("/MK << /CA 5 0 R >>", "")]
    [InlineData("", "")]
    public void AButtonTellsTheWordsOnIt(string look, string caption) =>
        Assert.Equal(caption, Assert.Single(PdfFormWidgetReader.ReadPage(Form(look), 0)).Caption);

    [Fact]
    public void AChainLongerThanTheCapEndsWithAnUnsupportedStep()
    {
        string many = string.Concat(Enumerable.Repeat("<< /S /Named /N /FirstPage >> ", 70));
        var steps = Steps($"/A << /S /Named /N /FirstPage /Next [{many}] >>");

        Assert.Equal(PdfFormButtonStepKind.Unsupported, steps[^1].Kind);
        Assert.Equal(64, steps.Count(s => s.Kind == PdfFormButtonStepKind.FirstPage));
    }

    [Fact]
    public void AChainThatTurnsInACircleEnds()
    {
        string loop = "/A << /S /ResetForm /Next 5 0 R >>";
        Assert.Contains(Steps(loop), s => s.Kind == PdfFormButtonStepKind.Unsupported);
    }
}
