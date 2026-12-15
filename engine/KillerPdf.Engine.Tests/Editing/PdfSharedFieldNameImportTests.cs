using System.Text;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;
using KillerPdf.Engine.Objects;
using Xunit;

namespace KillerPdf.Engine.Tests.Editing;

/// <summary>Forms that use the same field names, brought into one document.</summary>
public sealed class PdfSharedFieldNameImportTests
{
    [Theory]
    [InlineData("this.getField(\"a\\\"b\")", "this.getField(\"a\\\"b_2\")")]
    [InlineData("this.getField('a\\'b')", "this.getField('a\\'b_2')")]
    [InlineData("this.getField(\"a\\\\b\")", "this.getField(\"a\\\\b_2\")")]
    public void AScriptNamingAFieldWithAQuoteOrBackslashFollowsItsNewName(string script, string expected)
    {
        var renamed = new Dictionary<string, string> { ["a\"b"] = "a\"b_2", ["a'b"] = "a'b_2", ["a\\b"] = "a\\b_2" };

        Assert.Equal(expected, PdfFieldNameReferences.RewriteScript(script, renamed));
    }

    private const string Resources = "/DR << /Font << /Helv << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >> >>";

    private static string Text(string name, string value, int left = 10, string more = "") =>
        $"<< /Type /Annot /Subtype /Widget /FT /Tx /T {name} /V ({value}) /DA (/Helv 10 Tf 0 g) /P 3 0 R /Rect [{left} 10 {left + 80} 30] {more} >>";

    // Objects 1 to 3 are the catalog, the page tree and one 400 point wide page. The rest start at 4.
    private static byte[] Form(string fields, string annotations, string formMore, params string[] objects) => Assemble(
    [
        $"<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [{fields}] {Resources} {formMore} >> >>",
        "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 400 200] /Annots [{annotations}] >>",
        .. objects
    ]);

    private static byte[] OneField(string name, string value) => Form("4 0 R", "4 0 R", "", Text(name, value));

    private static byte[] Assemble(string[] objects)
    {
        var text = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        for (int index = 0; index < objects.Length; index++)
        {
            offsets.Add(text.Length);
            text.Append($"{index + 1} 0 obj\n{objects[index]}\nendobj\n");
        }
        int table = text.Length;
        text.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (int offset in offsets) text.Append($"{offset:D10} 00000 n \n");
        text.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(text.ToString());
    }

    private static byte[] Merge(byte[] target, params byte[][] sources)
    {
        var editor = new PdfIncrementalPageEditor(PdfDocument.Open(target));
        foreach (byte[] source in sources) editor.AddImportedDocument(PdfDocument.Open(source));
        return editor.Build();
    }

    private static string[] Fields(byte[] bytes)
    {
        PdfDocument document = PdfDocument.Open(bytes);
        return [.. Enumerable.Range(0, PdfPageInformation.Read(document).Count)
            .SelectMany(page => PdfFormWidgetReader.ReadPage(document, page)
                .Select(widget => $"{page + 1}:{widget.FieldName}={widget.Value}"))];
    }

    // Every string in every object of the file, which is where scripts and name lists end up.
    private static string Strings(byte[] bytes)
    {
        PdfDocument document = PdfDocument.Open(bytes);
        var found = new StringBuilder();
        var seen = new HashSet<int>();
        Visit(document.Trailer);
        return found.ToString();

        void Visit(PdfObject value)
        {
            switch (value)
            {
                case PdfIndirectReference reference when seen.Add(reference.ObjectNumber):
                    Visit(document.Resolve(reference));
                    break;
                case PdfArray array:
                    foreach (PdfObject item in array) Visit(item);
                    break;
                case PdfStream stream:
                    Visit(stream.Dictionary);
                    break;
                case PdfDictionary dictionary:
                    foreach (var entry in dictionary) Visit(entry.Value);
                    break;
                case PdfString text:
                    ReadOnlySpan<byte> raw = text.Bytes.Span;
                    found.AppendLine(raw.Length > 1 && raw[0] == 0xFE && raw[1] == 0xFF
                        ? Encoding.BigEndianUnicode.GetString(raw[2..]) : Encoding.Latin1.GetString(raw));
                    break;
            }
        }
    }

    [Fact]
    public void TwoFormsThatShareANameKeepBothValues()
    {
        byte[] merged = Merge(OneField("(price)", "one"), OneField("(price)", "two"));

        Assert.Equal(["1:price=one", "2:price_2=two"], Fields(merged));
    }

    [Fact]
    public void EachFurtherCopyGetsItsOwnName()
    {
        byte[] merged = Merge(OneField("(price)", "one"), OneField("(price)", "two"), OneField("(price)", "three"));

        Assert.Equal(["1:price=one", "2:price_2=two", "3:price_3=three"], Fields(merged));
        Assert.Equal(["1:price=one", "2:price_2=two", "3:price_3=three", "4:price_4=four"],
            Fields(Merge(merged, OneField("(price)", "four"))));
    }

    [Fact]
    public void ANewNameStepsOverNamesEitherFormAlreadyUses()
    {
        byte[] target = Form("4 0 R 5 0 R", "4 0 R 5 0 R", "", Text("(price)", "a"), Text("(price_2)", "b"));
        byte[] source = Form("4 0 R 5 0 R", "4 0 R 5 0 R", "", Text("(price)", "c"), Text("(price_3)", "d"));

        Assert.Equal(["1:price=a", "1:price_2=b", "2:price_4=c", "2:price_3=d"], Fields(Merge(target, source)));
    }

    [Fact]
    public void OneNameWrittenInTwoEncodingsIsStillOneName()
    {
        byte[] merged = Merge(OneField("(ab)", "one"), OneField("<FEFF00610062>", "two"));

        Assert.Equal(["1:ab=one", "2:ab_2=two"], Fields(merged));
    }

    [Fact]
    public void ANameAFormRepeatsItselfStaysSharedWithinThatForm()
    {
        byte[] twice = Form("4 0 R 5 0 R", "4 0 R 5 0 R", "", Text("(same)", "x"), Text("(same)", "x"));

        Assert.Equal(["1:same=x", "1:same=x", "2:other=y"], Fields(Merge(twice, OneField("(other)", "y"))));
        Assert.Equal(["1:other=y", "2:same=x", "2:same=x"], Fields(Merge(OneField("(other)", "y"), twice)));
        Assert.Equal(["1:same=x", "1:same=x", "2:same_2=x", "2:same_2=x"], Fields(Merge(twice, twice)));
    }

    [Fact]
    public void AFieldUnderAParentMovesWithItsWholeBranch()
    {
        byte[] form = Form("4 0 R", "5 0 R 6 0 R", "/CO [6 0 R]", "<< /T (bill) /Kids [5 0 R 6 0 R] >>",
            Text("(net)", "5", more: "/Parent 4 0 R"), Text("(tax)", "1", more: "/Parent 4 0 R"));

        Assert.Equal(["1:bill.net=5", "1:bill.tax=1", "2:bill_2.net=5", "2:bill_2.tax=1"], Fields(Merge(form, form)));
    }

    [Fact]
    public void BranchesOfOneParentThatDoNotMeetKeepTheirNames()
    {
        byte[] target = Form("4 0 R", "5 0 R", "", "<< /T (bill) /Kids [5 0 R] >>", Text("(net)", "5", more: "/Parent 4 0 R"));
        byte[] source = Form("4 0 R", "5 0 R", "", "<< /T (bill) /Kids [5 0 R] >>", Text("(tax)", "1", more: "/Parent 4 0 R"));

        Assert.Equal(["1:bill.net=5", "2:bill.tax=1"], Fields(Merge(target, source)));
    }

    // A total that kept the old names would add up the other document's fields.
    [Theory]
    [InlineData("AFSimple_Calculate(\"SUM\", new Array (\"a\", \"b\"));", "AFSimple_Calculate(\"SUM\", new Array (\"a_2\", \"b_2\"));")]
    [InlineData("AFSimple_Calculate('SUM', ['a','b','c'])", "AFSimple_Calculate('SUM', ['a_2','b_2','c'])")]
    [InlineData("AFSimple_Calculate(\"SUM\", \"a, b\")", "AFSimple_Calculate(\"SUM\", \"a_2, b_2\")")]
    [InlineData("event.value = this.getField(\"a\").value * 2; app.alert(\"a\");", "event.value = this.getField(\"a_2\").value * 2; app.alert(\"a\");")]
    [InlineData("/* getField(\"a\") */ getField(\"a\"); // getField(\"b\")", "/* getField(\"a\") */ getField(\"a_2\"); // getField(\"b\")")]
    [InlineData("x = s.replace(/[\"(]/g, ''); getField(\"b\")", "x = s.replace(/[\"(]/g, ''); getField(\"b_2\")")]
    [InlineData("this.resetForm([\"a\"]); this.submitForm(\"b\", false, false, [\"b\"])", "this.resetForm([\"a_2\"]); this.submitForm(\"b\", false, false, [\"b_2\"])")]
    [InlineData("getField(\"a\" + 1)", "getField(\"a\" + 1)")]
    public void AScriptInTheIncomingFormReadsItsOwnFields(string script, string expected)
    {
        string escaped = script.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
        foreach (bool stream in new[] { false, true })
        {
            byte[] form = Form("4 0 R 5 0 R 6 0 R", "4 0 R 5 0 R 6 0 R", "/CO [6 0 R]", Text("(a)", "1"), Text("(b)", "2"),
                Text("(sum)", "3", more: $"/AA << /C << /S /JavaScript /JS {(stream ? "7 0 R" : $"({escaped})")} >> >>"),
                $"<< /Length {script.Length} >>\nstream\n{script}\nendstream");

            byte[] merged = Merge(form, form);

            if (script != expected) Assert.Contains(expected + "\r\n", Strings(merged).ReplaceLineEndings("\r\n"));
            else Assert.DoesNotContain("a_2\"", Strings(merged));
            if (!stream) Assert.Contains(script + "\r\n", Strings(merged).ReplaceLineEndings("\r\n"));
        }
    }

    [Fact]
    public void ActionsAndLocksThatListFieldNamesFollowTheRename()
    {
        byte[] form = Form("4 0 R 5 0 R 6 0 R", "4 0 R 5 0 R 6 0 R 7 0 R 8 0 R 9 0 R", "", Text("(a)", "1"), Text("(b)", "2"),
            "<< /Type /Annot /Subtype /Widget /FT /Sig /T (seal) /P 3 0 R /Rect [0 0 0 0] /Lock << /Type /SigFieldLock /Action /Include /Fields [(a)] >> >>",
            "<< /Type /Annot /Subtype /Link /Rect [1 1 2 2] /A << /S /ResetForm /Fields [(a) 5 0 R (gone)] >> >>",
            "<< /Type /Annot /Subtype /Link /Rect [1 1 2 2] /A << /S /Hide /T (b) >> >>",
            "<< /Type /Annot /Subtype /Link /Rect [1 1 2 2] /A << /S /SubmitForm /F (http://example.test/a) /Fields 10 0 R >> >>",
            "[(b) 4 0 R]");

        string[] strings = Strings(Merge(form, form)).ReplaceLineEndings("\n").Split('\n');

        // Once as the renamed field, then once for every place that names it.
        Assert.Equal(3, strings.Count(text => text == "a_2"));
        Assert.Equal(3, strings.Count(text => text == "b_2"));
        Assert.Equal(2, strings.Count(text => text == "gone"));
        Assert.Equal(2, strings.Count(text => text == "http://example.test/a"));
    }

    [Fact]
    public void ACopiedPageKeepsItsOwnValuesBesideTheOriginal()
    {
        byte[] form = OneField("(price)", "one");
        PdfDocument document = PdfDocument.Open(form);

        byte[] copied = new PdfIncrementalPageEditor(document).InsertImportedPage(1, document, 0).Build();
        byte[] typed = new PdfIncrementalPageEditor(PdfDocument.Open(copied)).SetTextFieldValue("price_2", "two").Build();

        Assert.Equal(["1:price=one", "2:price_2=two"], Fields(typed));
    }

    // The tags reach the fields before the form does, so the names have to be settled first.
    [Fact]
    public void TaggedFormsThatShareANameKeepBothValues()
    {
        byte[] form = Assemble(
        [
            $"<< /Type /Catalog /Pages 2 0 R /MarkInfo << /Marked true >> /Lang (en) /StructTreeRoot 5 0 R /AcroForm << /Fields [4 0 R] {Resources} >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 400 200] /Tabs /S /Annots [4 0 R] >>",
            Text("(price)", "one", more: "/StructParent 0"),
            "<< /Type /StructTreeRoot /K 6 0 R /ParentTree << /Nums [0 7 0 R] >> /ParentTreeNextKey 1 >>",
            "<< /Type /StructElem /S /Document /P 5 0 R /K [7 0 R] >>",
            "<< /Type /StructElem /S /Form /P 6 0 R /Pg 3 0 R /K << /Type /OBJR /Obj 4 0 R /Pg 3 0 R >> >>"
        ]);

        byte[] merged = Merge(form, form);
        Assert.Equal(["1:price=one", "2:price_2=one"], Fields(merged));
        // The incoming form's font goes by a new name, and the field has to ask for it by that name.
        Assert.Equal("/KPF1 10 Tf 0 g", Assert.Single(
            PdfFormWidgetReader.ReadPage(PdfDocument.Open(merged), 1)).DefaultAppearance);
        Assert.Equal(["1:price=one", "2:price_2=one"], Fields(new PdfIncrementalPageEditor(PdfDocument.Open(form))
            .InsertImportedPage(1, PdfDocument.Open(form), 0).Build()));
        Assert.Equal(["1:price=one"], Fields(PdfSpreadDivider.Divide(PdfDocument.Open(form),
            [new PdfSpreadDivisionRequest(0, PdfSpreadDivisionDirection.Vertical)]).Document.ToArray()));
    }

    // Two choices under one tag, so one tag ends up naming both halves.
    [Theory]
    [InlineData("")]
    [InlineData("8 0 R")]
    public void ATagFollowsItsFieldToTheOtherHalf(string reference)
    {
        const string Right = "<< /Type /OBJR /Obj 5 0 R /Pg 3 0 R >>";
        byte[] form = Assemble(
        [
            $"<< /Type /Catalog /Pages 2 0 R /MarkInfo << /Marked true >> /Lang (en) /StructTreeRoot 6 0 R /AcroForm << /Fields [4 0 R 5 0 R] {Resources} >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 400 200] /Tabs /S /Annots [4 0 R 5 0 R] >>",
            Text("(a)", "1", more: "/StructParent 0"),
            Text("(b)", "2", 300, "/StructParent 1"),
            "<< /Type /StructTreeRoot /K 7 0 R /ParentTree << /Nums [0 7 0 R 1 7 0 R] >> /ParentTreeNextKey 2 >>",
            $"<< /Type /StructElem /S /Form /P 6 0 R /Pg 3 0 R /K [<< /Type /OBJR /Obj 4 0 R /Pg 3 0 R >> {(reference.Length > 0 ? reference : Right)}] >>",
            Right
        ]);

        PdfDocument divided = PdfDocument.Open(PdfSpreadDivider.Divide(PdfDocument.Open(form),
            [new PdfSpreadDivisionRequest(0, PdfSpreadDivisionDirection.Vertical)]).Document);

        var tag = (PdfDictionary)divided.Resolve(new PdfIndirectReference(7, 0));
        PdfDictionary[] kids = [.. ((PdfArray)tag[new PdfName("K"u8)]).Select(kid =>
            (PdfDictionary)(kid is PdfIndirectReference target ? divided.Resolve(target) : kid))];
        Assert.Equal([3, ((PdfIndirectReference)((PdfDictionary)divided.Resolve(new PdfIndirectReference(5, 0)))[new PdfName("P"u8)]).ObjectNumber],
            kids.Select(kid => ((PdfIndirectReference)kid[new PdfName("Pg"u8)]).ObjectNumber));
        Assert.NotEqual(3, ((PdfIndirectReference)kids[1][new PdfName("Pg"u8)]).ObjectNumber);
    }

    // The total on the right adds up fields on the left, so the halves have to stay one form.
    [Fact]
    public void ADividedSpreadPutsEachFieldOnTheHalfThatShowsIt()
    {
        byte[] form = Form("4 0 R 5 0 R 6 0 R", "4 0 R 5 0 R 6 0 R 7 0 R", "/CO [5 0 R]", Text("(left)", "1"),
            Text("(right)", "2", 300, "/AA << /C << /S /JavaScript /JS (AFSimple_Calculate\\(\"SUM\", [\"left\"]\\)) >> >>"),
            Text("(middle)", "3", 150), "<< /Type /Annot /Subtype /Link /Rect [1 1 2 2] >>");

        byte[] divided = PdfSpreadDivider.Divide(PdfDocument.Open(form),
            [new PdfSpreadDivisionRequest(0, PdfSpreadDivisionDirection.Vertical)]).Document.ToArray();

        Assert.Equal(["1:left=1", "1:middle=3", "2:right=2"], Fields(divided));
        Assert.Contains("[\"left\"]", Strings(divided));
        PdfDocument document = PdfDocument.Open(divided);
        var catalog = (PdfDictionary)document.Resolve((PdfIndirectReference)document.Trailer[new PdfName("Root"u8)]);
        var acroForm = (PdfDictionary)catalog[new PdfName("AcroForm"u8)];
        Assert.Equal(3, ((PdfArray)acroForm[new PdfName("Fields"u8)]).Count);
        // The moved field says which page it is on now.
        var moved = (PdfDictionary)document.Resolve(new PdfIndirectReference(5, 0));
        var page = (PdfDictionary)document.Resolve((PdfIndirectReference)moved[new PdfName("P"u8)]);
        Assert.Equal(200, Assert.IsType<PdfInteger>(((PdfArray)page[new PdfName("CropBox"u8)])[0]).Value);
    }

    [Fact]
    public void SeveralSpreadsDivideInOneGo()
    {
        byte[] two = Merge(Form("4 0 R 5 0 R", "4 0 R 5 0 R", "", Text("(a)", "1"), Text("(b)", "2", 300)),
            Form("4 0 R 5 0 R", "4 0 R 5 0 R", "", Text("(c)", "3"), Text("(d)", "4", 300)));

        byte[] divided = PdfSpreadDivider.Divide(PdfDocument.Open(two),
        [
            new PdfSpreadDivisionRequest(0, PdfSpreadDivisionDirection.Vertical),
            new PdfSpreadDivisionRequest(1, PdfSpreadDivisionDirection.Vertical)
        ]).Document.ToArray();

        Assert.Equal(["1:a=1", "2:b=2", "3:c=3", "4:d=4"], Fields(divided));
        byte[] typed = new PdfIncrementalPageEditor(PdfDocument.Open(divided)).SetTextFieldValue("d", "new").Build();
        Assert.Equal(["1:a=1", "2:b=2", "3:c=3", "4:d=new"], Fields(typed));
    }
}
