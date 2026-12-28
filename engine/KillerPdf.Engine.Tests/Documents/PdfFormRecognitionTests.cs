using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;
using KillerPdf.Engine.Objects;
using KillerPdf.Engine.Writing;
using System.Text.Json;
using Xunit;

namespace KillerPdf.Engine.Tests.Documents;

public sealed class PdfFormRecognitionTests
{
    [Theory]
    [InlineData(100, 50, 120, 70, 280, 90)]
    [InlineData(-100, -50, -80, -30, 80, -10)]
    public void RecognizerPreservesAbsoluteBoundsOnCroppedPages(
        double cropLeft, double cropBottom, double left, double bottom,
        double right, double top)
    {
        var content = new PdfContentStreamBuilder()
            .Rectangle(left, bottom, 160, 20).Stroke()
            .BeginText().SetFont(PdfStandardFont.Helvetica, 12)
            .MoveText(left, top + 10).ShowLatin1Text("Customer name:").EndText();
        byte[] source = new PdfIncrementalPageEditor(PdfDocument.Open(
                new PdfDocumentBuilder().AddPage(600, 800, content).Build()))
            .SetCropBox(0, cropLeft, cropBottom, 400, 650).Build();
        byte[] original = (byte[])source.Clone();
        PdfDocument document = PdfDocument.Open(source);

        PdfFormRecognitionReview review = PdfFormRecognizer.Recognize(document);

        PdfFormFieldProposal proposal = Assert.Single(review.Proposals);
        Assert.Equal(new PdfContentBounds(left, bottom, right, top), proposal.Bounds);
        Assert.Equal("customer_name", proposal.SuggestedName);
        Assert.Equal("Customer name", proposal.SuggestedTooltip);
        PdfDocument reopened = PdfDocument.Open(review.Accept(proposal.Id).ApplyAccepted(document));
        PdfFormWidgetInfo widget = Assert.Single(PdfFormWidgetReader.ReadPage(reopened, 0));
        Assert.Equal(left, widget.Left);
        Assert.Equal(bottom, widget.Bottom);
        Assert.Equal(right, widget.Right);
        Assert.Equal(top, widget.Top);
        Assert.Empty(PdfFormWidgetReader.ReadPage(document, 0));
        Assert.Equal(original, source);
        Assert.Empty(PdfFormRecognizer.Recognize(reopened).Proposals);
    }

    [Theory]
    [InlineData(100, 50, 120, 70, 280, 90, true)]
    [InlineData(-100, -50, -80, -30, 80, -10, true)]
    [InlineData(100, 50, 120, 70, 280, 90, false)]
    [InlineData(-100, -50, -80, -30, 80, -10, false)]
    public void RecognizerUsesInheritedCropOrDefaultMediaBoxOrigin(
        long boxLeft, long boxBottom, long left, long bottom, long right, long top,
        bool explicitCrop)
    {
        var content = new PdfContentStreamBuilder()
            .Rectangle(left, bottom, 160, 20).Stroke()
            .BeginText().SetFont(PdfStandardFont.Helvetica, 12)
            .MoveText(left, top + 10).ShowLatin1Text("Customer name:").EndText();
        PdfDocument initial = PdfDocument.Open(new PdfDocumentBuilder()
            .AddPage(600, 800, content).Build());
        static PdfName Name(string value) => new(System.Text.Encoding.ASCII.GetBytes(value));
        var catalog = (PdfDictionary)initial.Resolve((PdfIndirectReference)initial.Trailer[Name("Root")]);
        var pagesReference = (PdfIndirectReference)catalog[Name("Pages")];
        var pages = (PdfDictionary)initial.Resolve(pagesReference);
        var pageReference = (PdfIndirectReference)Assert.Single((PdfArray)pages[Name("Kids")]);
        var page = (PdfDictionary)initial.Resolve(pageReference);
        var box = new PdfArray([new PdfInteger(boxLeft), new PdfInteger(boxBottom),
            new PdfInteger(boxLeft + 400), new PdfInteger(boxBottom + 650)]);
        var parentEntries = pages.Where(entry => !entry.Key.Equals(Name("MediaBox")))
            .Append(new KeyValuePair<PdfName, PdfObject>(Name("MediaBox"), box));
        if (explicitCrop)
            parentEntries = parentEntries.Append(
                new KeyValuePair<PdfName, PdfObject>(Name("CropBox"), box));
        byte[] source = new PdfIncrementalUpdateBuilder(initial)
            .ReplaceObject(pagesReference.ObjectNumber, new PdfDictionary(parentEntries))
            .ReplaceObject(pageReference.ObjectNumber, new PdfDictionary(page.Where(entry =>
                !entry.Key.Equals(Name("MediaBox")) && !entry.Key.Equals(Name("CropBox")))))
            .Build();
        byte[] original = (byte[])source.Clone();
        PdfDocument document = PdfDocument.Open(source);

        PdfFormRecognitionReview review = PdfFormRecognizer.Recognize(document);

        PdfFormFieldProposal proposal = Assert.Single(review.Proposals);
        Assert.Equal(new PdfContentBounds(left, bottom, right, top), proposal.Bounds);
        Assert.Equal("customer_name", proposal.SuggestedName);
        Assert.Equal("Customer name", proposal.SuggestedTooltip);
        PdfDocument reopened = PdfDocument.Open(review.Accept(proposal.Id).ApplyAccepted(document));
        PdfFormWidgetInfo widget = Assert.Single(PdfFormWidgetReader.ReadPage(reopened, 0));
        Assert.Equal(left, widget.Left);
        Assert.Equal(bottom, widget.Bottom);
        Assert.Equal(right, widget.Right);
        Assert.Equal(top, widget.Top);
        Assert.Empty(PdfFormWidgetReader.ReadPage(document, 0));
        Assert.Equal(original, source);
        Assert.Empty(PdfFormRecognizer.Recognize(reopened).Proposals);
    }

    [Fact]
    public void RecognizerProposesDigitalRectanglesWithoutChangingTheDocument()
    {
        var content = new PdfContentStreamBuilder()
            .Rectangle(10, 10, 18, 18).Stroke()
            .Rectangle(40, 10, 140, 20).Stroke()
            .Rectangle(10, 80, 180, 80).Stroke();
        byte[] source = new PdfDocumentBuilder()
            .AddPage(240, 200, content).Build();
        PdfDocument document = PdfDocument.Open(source);

        PdfFormRecognitionReview review = PdfFormRecognizer.Recognize(document);

        Assert.Equal(2, review.Proposals.Count);
        Assert.Contains(review.Proposals,
            proposal => proposal.Kind == PdfRecognizedFieldKind.CheckBox);
        Assert.Contains(review.Proposals,
            proposal => proposal.Kind == PdfRecognizedFieldKind.Text);
        Assert.All(review.Proposals, proposal =>
            Assert.Equal(PdfFormProposalStatus.Proposed, proposal.Status));
        Assert.All(review.Proposals, proposal => Assert.StartsWith("page-1-path-", proposal.Id));
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfFormRecognizer.Recognize(
            document, new PdfFormRecognitionOptions { MinimumDimension = 0 }));
    }

    [Fact]
    public void RecognizerAssociatesConservativeNearbyLabels()
    {
        var content = new PdfContentStreamBuilder()
            .BeginText().SetFont(PdfStandardFont.Helvetica, 12)
            .MoveText(10, 52).ShowLatin1Text("Customer name:").EndText()
            .Rectangle(110, 45, 100, 20).Stroke()
            .Rectangle(20, 15, 18, 18).Stroke()
            .BeginText().SetFont(PdfStandardFont.Helvetica, 12)
            .MoveText(44, 20).ShowLatin1Text("Subscribe").EndText();
        PdfDocument document = PdfDocument.Open(new PdfDocumentBuilder()
            .AddPage(240, 100, content).Build());

        PdfFormRecognitionReview review = PdfFormRecognizer.Recognize(document);

        PdfFormFieldProposal text = review.Proposals.Single(proposal =>
            proposal.Kind == PdfRecognizedFieldKind.Text);
        PdfFormFieldProposal checkBox = review.Proposals.Single(proposal =>
            proposal.Kind == PdfRecognizedFieldKind.CheckBox);
        Assert.Equal("customer_name", text.SuggestedName);
        Assert.Equal("Customer name", text.SuggestedTooltip);
        Assert.Equal("subscribe", checkBox.SuggestedName);
        Assert.Equal("Subscribe", checkBox.SuggestedTooltip);
        Assert.All(review.Proposals, proposal =>
            Assert.Equal(PdfFormProposalStatus.Proposed, proposal.Status));
    }

    [Fact]
    public void ReviewRequiresEveryProposalToBeDecidedBeforeApply()
    {
        var review = new PdfFormRecognitionReview([
            Proposal("name", 0, 0.98), Proposal("signature", 1, 0.72)]);

        PdfFormRecognitionReview decided = review
            .Accept("name", "customer.name", PdfRecognizedFieldKind.Text,
                new PdfContentBounds(10, 20, 210, 44), "Customer name")
            .Reject("signature");

        Assert.False(review.IsReadyToApply);
        Assert.True(decided.IsReadyToApply);
        PdfFormFieldProposal accepted = Assert.Single(decided.Accepted);
        Assert.Equal("customer.name", accepted.SuggestedName);
        Assert.Equal("Customer name", accepted.SuggestedTooltip);
        Assert.Equal(200, accepted.Bounds.Width);
        Assert.All(review.Proposals, item => Assert.Equal(PdfFormProposalStatus.Proposed, item.Status));
    }

    [Fact]
    public void ReviewOrdersProposalsAndRejectsDuplicateIds()
    {
        var review = new PdfFormRecognitionReview([
            new("lower", 0, new PdfContentBounds(10, 10, 30, 20), PdfRecognizedFieldKind.CheckBox, 1, "lower"),
            new("later", 1, new PdfContentBounds(0, 0, 10, 10), PdfRecognizedFieldKind.Text, 1, "later"),
            new("upper", 0, new PdfContentBounds(5, 50, 25, 60), PdfRecognizedFieldKind.Text, 1, "upper")]);

        Assert.Equal(["upper", "lower", "later"], review.Proposals.Select(item => item.Id));
        Assert.Throws<ArgumentException>(() => new PdfFormRecognitionReview([
            Proposal("same", 0, 1), Proposal("same", 1, 1)]));
    }

    [Fact]
    public void ReviewAlignsAndDistributesSelectedProposalsImmutably()
    {
        var original = new PdfFormRecognitionReview([
            new("left", 0, new PdfContentBounds(10, 10, 30, 30),
                PdfRecognizedFieldKind.Text, 1, "left"),
            new("middle", 0, new PdfContentBounds(50, 20, 80, 50),
                PdfRecognizedFieldKind.Text, 1, "middle"),
            new("right", 0, new PdfContentBounds(110, 15, 150, 40),
                PdfRecognizedFieldKind.Text, 1, "right")]);

        PdfFormRecognitionReview aligned = original.Align(
            ["left", "middle", "right"], PdfFormProposalAlignment.Top);
        Assert.Equal([30d, 20d, 25d], aligned.Proposals
            .OrderBy(item => item.Bounds.Left).Select(item => item.Bounds.Bottom));
        Assert.Equal(10, original.Proposals.Single(item => item.Id == "left").Bounds.Bottom);

        PdfFormRecognitionReview distributed = aligned.Distribute(
            ["left", "middle", "right"], PdfFormProposalDistribution.Horizontal);
        Assert.Equal([10d, 55d, 110d], distributed.Proposals
            .OrderBy(item => item.Bounds.Left).Select(item => item.Bounds.Left));
        Assert.All(distributed.Proposals, item =>
            Assert.Equal(PdfFormProposalStatus.Proposed, item.Status));
    }

    [Fact]
    public void ReviewLayoutRejectsInvalidSelections()
    {
        var review = new PdfFormRecognitionReview([
            Proposal("first", 0, 1), Proposal("second", 1, 1),
            new("third", 0, new PdfContentBounds(10, 0, 110, 20),
                PdfRecognizedFieldKind.Text, 1, "third"),
            new("fourth", 0, new PdfContentBounds(20, 0, 120, 20),
                PdfRecognizedFieldKind.Text, 1, "fourth")]);

        Assert.Throws<ArgumentException>(() => review.Align(
            ["first", "second"], PdfFormProposalAlignment.Left));
        Assert.Throws<ArgumentException>(() => review.Distribute(
            ["first", "third"], PdfFormProposalDistribution.Horizontal));
        Assert.Throws<InvalidOperationException>(() => review.Distribute(
            ["first", "third", "fourth"], PdfFormProposalDistribution.Horizontal));
    }

    [Fact]
    public void ReviewDuplicatesProposalsAndAppliesBulkDecisionsImmutably()
    {
        var style = new PdfFormFieldAppearanceStyle
        {
            BorderColor = new PdfRgbColor(0.1, 0.2, 0.3),
            BorderWidth = 2
        };
        var original = new PdfFormRecognitionReview([
            new PdfFormFieldProposal("name", 0, new PdfContentBounds(10, 10, 110, 30),
                PdfRecognizedFieldKind.Text, 0.95, "name", suggestedTooltip: "Name",
                suggestedValue: "Alice", suggestedRequired: true, suggestedFontSize: 9,
                suggestedAppearanceStyle: style, suggestedMappingName: "customer_name",
                suggestedDefaultValue: "Guest"),
            Proposal("unused", 0, 0.8)]);

        PdfFormRecognitionReview duplicated = original.Duplicate(
            "name", "name-copy", "name.copy", new PdfContentBounds(10, 50, 110, 70));
        PdfFormRecognitionReview decided = duplicated
            .AcceptMany(["name", "name-copy"])
            .RejectMany(["unused"]);

        Assert.All(original.Proposals,
            item => Assert.Equal(PdfFormProposalStatus.Proposed, item.Status));
        PdfFormFieldProposal copy = duplicated.Proposals.Single(item => item.Id == "name-copy");
        Assert.Equal(PdfFormProposalStatus.Proposed, copy.Status);
        Assert.Equal("name.copy", copy.SuggestedName);
        Assert.Equal("Alice", copy.SuggestedValue);
        Assert.True(copy.SuggestedRequired);
        Assert.Equal(9, copy.SuggestedFontSize);
        Assert.Equal(style, copy.SuggestedAppearanceStyle);
        Assert.Equal("customer_name", copy.SuggestedMappingName);
        Assert.Equal("Guest", copy.SuggestedDefaultValue);
        Assert.False(duplicated.IsReadyToApply);
        Assert.True(decided.IsReadyToApply);
        Assert.Equal(["name-copy", "name"], decided.Accepted.Select(item => item.Id));
        Assert.Throws<ArgumentException>(() => original.AcceptMany([]));
        Assert.Throws<ArgumentException>(() => original.RejectMany(["name", "name"]));
        Assert.Throws<KeyNotFoundException>(() => original.AcceptMany(["missing"]));
        Assert.Throws<ArgumentException>(() => original.Duplicate(
            "name", "unused", "copy", new PdfContentBounds(0, 0, 10, 10)));
    }

    [Fact]
    public void ReviewExportsOrderedProposalsAndDecisionsAsJson()
    {
        var review = new PdfFormRecognitionReview([
            Proposal("second", 1, 0.7),
            Proposal("first", 0, 0.9)
        ]).Accept("first", mappingName: "first_export").Reject("second");

        using JsonDocument json = JsonDocument.Parse(review.ToJson());
        JsonElement root = json.RootElement;

        Assert.Equal(1, root.GetProperty("version").GetInt32());
        Assert.True(root.GetProperty("isReadyToApply").GetBoolean());
        JsonElement proposals = root.GetProperty("proposals");
        Assert.Equal("first", proposals[0].GetProperty("id").GetString());
        Assert.Equal((int)PdfFormProposalStatus.Accepted,
            proposals[0].GetProperty("status").GetInt32());
        Assert.Equal("first_export",
            proposals[0].GetProperty("suggestedMappingName").GetString());
        Assert.Equal("second", proposals[1].GetProperty("id").GetString());
        Assert.Equal((int)PdfFormProposalStatus.Rejected,
            proposals[1].GetProperty("status").GetInt32());
        string text = review.ToText();
        Assert.Contains("Form proposals: 2, accepted 1, pending 0, rejected 1", text,
            StringComparison.Ordinal);
        Assert.Contains("Ready to apply: yes", text, StringComparison.Ordinal);
        Assert.Contains("first: page 1, Text, Accepted, name \"first\", confidence 0.9", text,
            StringComparison.Ordinal);
        Assert.Contains("second: page 2, Text, Rejected", text, StringComparison.Ordinal);
        Assert.Contains("Bounds:", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ProposalRejectsInvalidGeometryAndConfidence()
    {
        Assert.Throws<ArgumentException>(() => new PdfFormFieldProposal("bad", 0,
            new PdfContentBounds(10, 10, 10, 20), PdfRecognizedFieldKind.Text, 1, "bad"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PdfFormFieldProposal("bad", 0,
            new PdfContentBounds(0, 0, 10, 20), PdfRecognizedFieldKind.Text, 1.01, "bad"));
        Assert.Throws<ArgumentException>(() => new PdfFormFieldProposal("bad", 0,
            new PdfContentBounds(0, 0, 10, 20), PdfRecognizedFieldKind.Text, 1, "bad",
            suggestedChecked: true));
        Assert.Throws<ArgumentException>(() => new PdfFormFieldProposal("bad", 0,
            new PdfContentBounds(0, 0, 10, 20), PdfRecognizedFieldKind.CheckBox, 1, "bad",
            suggestedDoNotScroll: true));
        Assert.Throws<ArgumentException>(() => new PdfFormFieldProposal("bad", 0,
            new PdfContentBounds(0, 0, 10, 20), PdfRecognizedFieldKind.Signature, 1, "bad",
            suggestedAlignment: PdfTextFieldAlignment.Center));
    }

    [Fact]
    public void ReviewedBasicProposalsPersistAsFormFields()
    {
        PdfDocument document = PdfDocument.Open(new PdfDocumentBuilder().AddBlankPage(300, 300).Build());
        var pending = new PdfFormRecognitionReview([
            Proposal("text", 0, 1),
            new("check", 0, new PdfContentBounds(110, 10, 130, 30),
                PdfRecognizedFieldKind.CheckBox, 1, "check"),
            new("signature", 0, new PdfContentBounds(10, 50, 150, 80),
                PdfRecognizedFieldKind.Signature, 1, "signature")]);
        Assert.Throws<InvalidOperationException>(() => pending.ApplyAccepted(document));

        PdfFormRecognitionReview reviewed = pending.Accept("text", tooltip: "Text value",
                readOnly: true, required: true, multiline: true,
                mappingName: "customer_text")
            .Accept("check", tooltip: "Check value")
            .Accept("signature", tooltip: "Approval signature");
        PdfDocument reopened = PdfDocument.Open(reviewed.ApplyAccepted(document));
        IReadOnlyList<PdfFormWidgetInfo> widgets = PdfFormWidgetReader.ReadPage(reopened, 0);

        Assert.Equal(3, widgets.Count);
        Assert.Contains(widgets, widget => widget.FieldName == "text" && widget.FieldKind == PdfFormFieldKind.Text);
        Assert.Contains(widgets, widget => widget.FieldName == "check" && widget.FieldKind == PdfFormFieldKind.Button);
        Assert.Contains(widgets, widget => widget.FieldName == "signature" && widget.FieldKind == PdfFormFieldKind.Signature);
        Assert.Equal("Text value", widgets.Single(widget => widget.FieldName == "text").Tooltip);
        Assert.Equal("customer_text",
            widgets.Single(widget => widget.FieldName == "text").MappingName);
        Assert.Equal(3 | 4096,
            widgets.Single(widget => widget.FieldName == "text").Flags & (3 | 4096));
        Assert.Equal("Check value", widgets.Single(widget => widget.FieldName == "check").Tooltip);
        Assert.Equal("Approval signature",
            widgets.Single(widget => widget.FieldName == "signature").Tooltip);
    }

    [Fact]
    public void ReviewedTextAndCheckboxValuesPersist()
    {
        PdfDocument document = PdfDocument.Open(
            new PdfDocumentBuilder().AddBlankPage(300, 300).Build());
        var review = new PdfFormRecognitionReview([
            new("name", 0, new PdfContentBounds(10, 10, 150, 30),
                PdfRecognizedFieldKind.Text, 1, "name", suggestedValue: "Alice"),
            new("approved", 0, new PdfContentBounds(10, 50, 30, 70),
                PdfRecognizedFieldKind.CheckBox, 1, "approved",
                suggestedValue: "Approved", suggestedChecked: true,
                suggestedDefaultChecked: false)])
            .Accept("name")
            .Accept("approved");

        IReadOnlyList<PdfFormWidgetInfo> widgets = PdfFormWidgetReader.ReadPage(
            PdfDocument.Open(review.ApplyAccepted(document)), 0);

        Assert.Equal("Alice", widgets.Single(widget => widget.FieldName == "name").Value);
        PdfFormWidgetInfo approved = widgets.Single(widget => widget.FieldName == "approved");
        Assert.Equal("/Approved", approved.Value);
        Assert.Equal("/Approved", approved.OnValue);
        Assert.Equal("/Off", approved.DefaultValue);
    }

    [Fact]
    public void ReviewedTextAndChoiceDefaultValuesPersistIndependently()
    {
        PdfDocument document = PdfDocument.Open(
            new PdfDocumentBuilder().AddBlankPage(300, 300).Build());
        var review = new PdfFormRecognitionReview([
            new("name", 0, new PdfContentBounds(10, 10, 150, 30),
                PdfRecognizedFieldKind.Text, 1, "name", suggestedValue: "Alice"),
            new("country", 0, new PdfContentBounds(10, 50, 150, 70),
                PdfRecognizedFieldKind.DropDown, 1, "country",
                suggestedOptions: ["US", "CA"], suggestedValue: "CA")])
            .Accept("name", defaultValue: "Guest")
            .Accept("country", defaultValue: "US");

        IReadOnlyList<PdfFormWidgetInfo> widgets = PdfFormWidgetReader.ReadPage(
            PdfDocument.Open(review.ApplyAccepted(document)), 0);

        PdfFormWidgetInfo name = widgets.Single(widget => widget.FieldName == "name");
        Assert.Equal("Alice", name.Value);
        Assert.Equal("Guest", name.DefaultValue);
        PdfFormWidgetInfo country = widgets.Single(widget => widget.FieldName == "country");
        Assert.Equal("CA", country.Value);
        Assert.Equal("US", country.DefaultValue);
    }

    [Fact]
    public void ReviewedTextAndChoiceLayoutBehaviorsPersist()
    {
        PdfDocument document = PdfDocument.Open(
            new PdfDocumentBuilder().AddBlankPage(300, 300).Build());
        var review = new PdfFormRecognitionReview([
            new("notes", 0, new PdfContentBounds(10, 10, 150, 50),
                PdfRecognizedFieldKind.Text, 1, "notes", suggestedMultiline: true,
                suggestedDoNotScroll: true,
                suggestedAlignment: PdfTextFieldAlignment.Right),
            new("country", 0, new PdfContentBounds(10, 70, 150, 90),
                PdfRecognizedFieldKind.DropDown, 1, "country",
                suggestedOptions: ["US", "CA"],
                suggestedAlignment: PdfTextFieldAlignment.Center)])
            .Accept("notes")
            .Accept("country");

        IReadOnlyList<PdfFormWidgetInfo> widgets = PdfFormWidgetReader.ReadPage(
            PdfDocument.Open(review.ApplyAccepted(document)), 0);

        PdfFormWidgetInfo notes = widgets.Single(widget => widget.FieldName == "notes");
        Assert.Equal(PdfTextFieldAlignment.Right, notes.Alignment);
        Assert.NotEqual(0, notes.Flags & (1L << 23));
        Assert.Equal(PdfTextFieldAlignment.Center,
            widgets.Single(widget => widget.FieldName == "country").Alignment);
    }

    [Fact]
    public void ReviewedFontSizeAndAppearancePersist()
    {
        PdfDocument document = PdfDocument.Open(
            new PdfDocumentBuilder().AddBlankPage(300, 300).Build());
        var style = new PdfFormFieldAppearanceStyle
        {
            BackgroundColor = new PdfRgbColor(0.9, 0.8, 0.7),
            BorderColor = new PdfRgbColor(0.1, 0.2, 0.3),
            TextColor = new PdfRgbColor(0.4, 0.5, 0.6),
            BorderWidth = 2
        };
        var review = new PdfFormRecognitionReview([
            new PdfFormFieldProposal("name", 0, new PdfContentBounds(10, 10, 150, 40),
                PdfRecognizedFieldKind.Text, 1, "name")])
            .Accept("name", fontSize: 9, appearanceStyle: style, noExport: true,
                visibility: PdfFormFieldVisibility.HiddenButPrintable);

        PdfFormWidgetInfo widget = Assert.Single(PdfFormWidgetReader.ReadPage(
            PdfDocument.Open(review.ApplyAccepted(document)), 0));

        Assert.Contains(" 9 Tf ", widget.DefaultAppearance, StringComparison.Ordinal);
        Assert.Contains("0.4 0.5 0.6 rg", widget.DefaultAppearance, StringComparison.Ordinal);
        Assert.Equal(style.BackgroundColor, widget.BackgroundColor);
        Assert.Equal(style.BorderColor, widget.BorderColor);
        Assert.NotEqual(0, widget.Flags & (1L << 2));
        Assert.Equal(36, widget.AnnotationFlags);
    }

    [Fact]
    public void ReviewedTextEntryBehaviorPersists()
    {
        PdfDocument document = PdfDocument.Open(
            new PdfDocumentBuilder().AddBlankPage(300, 300).Build());
        var review = new PdfFormRecognitionReview([
            new PdfFormFieldProposal("code", 0, new PdfContentBounds(10, 10, 150, 40),
                PdfRecognizedFieldKind.Text, 1, "code")])
            .Accept("code", doNotScroll: true, doNotSpellCheck: true,
                comb: true, maximumLength: 8);

        PdfFormWidgetInfo widget = Assert.Single(PdfFormWidgetReader.ReadPage(
            PdfDocument.Open(review.ApplyAccepted(document)), 0));

        Assert.Equal(8, widget.MaximumLength);
        Assert.NotEqual(0, widget.Flags & (1L << 22));
        Assert.NotEqual(0, widget.Flags & (1L << 23));
        Assert.NotEqual(0, widget.Flags & (1L << 24));
    }

    [Fact]
    public void ReviewedTextEntryBehaviorRejectsIncompatibleSettings()
    {
        Assert.Throws<ArgumentException>(() => new PdfFormFieldProposal(
            "choice", 0, new PdfContentBounds(10, 10, 150, 40),
            PdfRecognizedFieldKind.DropDown, 1, "choice", suggestedPassword: true));
        Assert.Throws<ArgumentException>(() => new PdfFormFieldProposal(
            "password", 0, new PdfContentBounds(10, 10, 150, 40),
            PdfRecognizedFieldKind.Text, 1, "password", suggestedMultiline: true,
            suggestedPassword: true));
        Assert.Throws<ArgumentException>(() => new PdfFormFieldProposal(
            "comb", 0, new PdfContentBounds(10, 10, 150, 40),
            PdfRecognizedFieldKind.Text, 1, "comb", suggestedComb: true));
        Assert.Throws<ArgumentException>(() => new PdfFormFieldProposal(
            "text", 0, new PdfContentBounds(10, 10, 150, 40),
            PdfRecognizedFieldKind.Text, 1, "text", suggestedDefaultChecked: true));
        Assert.Throws<ArgumentException>(() => new PdfFormFieldProposal(
            "choice", 0, new PdfContentBounds(10, 10, 150, 40),
            PdfRecognizedFieldKind.DropDown, 1, "choice",
            suggestedOptions: ["One", "Two"], suggestedOptionExportValues: ["1"]));
    }

    [Fact]
    public void ReviewedChoiceProposalsPersistAsFormFields()
    {
        PdfDocument document = PdfDocument.Open(new PdfDocumentBuilder().AddBlankPage(300, 300).Build());
        var review = new PdfFormRecognitionReview([
            new("country", 0, new PdfContentBounds(10, 10, 150, 30),
                PdfRecognizedFieldKind.DropDown, 1, "country",
                suggestedOptions: ["United States", "Canada"],
                suggestedValue: "CA", suggestedOptionExportValues: ["US", "CA"]),
            new("custom", 0, new PdfContentBounds(10, 50, 150, 70),
                PdfRecognizedFieldKind.EditableComboBox, 1, "custom"),
            new("region", 0, new PdfContentBounds(10, 90, 150, 140),
                PdfRecognizedFieldKind.ListBox, 1, "region")])
            .Accept("country", tooltip: "Country")
            .Accept("custom", options: ["North", "South"], value: "Custom")
            .Accept("region", options: ["East", "West"], value: "West");

        PdfDocument reopened = PdfDocument.Open(review.ApplyAccepted(document));
        IReadOnlyList<PdfFormWidgetInfo> widgets = PdfFormWidgetReader.ReadPage(reopened, 0);

        Assert.Equal(3, widgets.Count);
        Assert.All(widgets, widget => Assert.Equal(PdfFormFieldKind.Choice, widget.FieldKind));
        PdfFormWidgetInfo country = widgets.Single(widget => widget.FieldName == "country");
        Assert.Equal("Country", country.Tooltip);
        Assert.Equal("CA", country.Value);
        Assert.Equal("Canada",
            country.Options.Single(option => option.ExportValue == "CA").DisplayValue);
    }

    [Fact]
    public void ReviewedMultiSelectValuesPersistThroughDuplicationAndAuthoring()
    {
        PdfDocument document = PdfDocument.Open(
            new PdfDocumentBuilder().AddBlankPage(300, 300).Build());
        var review = new PdfFormRecognitionReview([
            new PdfFormFieldProposal("regions", 0,
                new PdfContentBounds(10, 10, 150, 80),
                PdfRecognizedFieldKind.ListBox, 1, "regions",
                suggestedOptions: ["North", "South", "West"],
                suggestedOptionExportValues: ["N", "S", "W"],
                suggestedMultiSelect: true,
                suggestedSelectedValues: ["N", "W"],
                suggestedDefaultValues: ["S", "W"])
        ]).Duplicate("regions", "regions-copy", "regions.copy",
            new PdfContentBounds(10, 100, 150, 170));

        PdfFormFieldProposal copy = review.Proposals.Single(item =>
            item.Id == "regions-copy");
        Assert.True(copy.SuggestedMultiSelect);
        Assert.Equal(["N", "W"], copy.SuggestedValues);
        Assert.Equal(["S", "W"], copy.SuggestedDefaultValues);

        PdfFormRecognitionReview accepted = review.Accept("regions")
            .Reject("regions-copy");
        using JsonDocument json = JsonDocument.Parse(accepted.ToJson());
        JsonElement proposal = json.RootElement.GetProperty("proposals")[0];
        Assert.True(proposal.GetProperty("suggestedMultiSelect").GetBoolean());
        Assert.Equal(["N", "W"], proposal.GetProperty("suggestedValues")
            .EnumerateArray().Select(value => value.GetString()));

        PdfFormWidgetInfo widget = Assert.Single(PdfFormWidgetReader.ReadPage(
            PdfDocument.Open(accepted.ApplyAccepted(document)), 0));
        Assert.NotEqual(0, widget.Flags & (1L << 21));
        Assert.Equal(["N", "W"], widget.Values);
        Assert.Equal(["S", "W"], widget.DefaultValues);
    }

    [Fact]
    public void ReviewedMultiSelectValuesRejectInvalidProposals()
    {
        Assert.Throws<ArgumentException>(() => new PdfFormFieldProposal(
            "country", 0, new PdfContentBounds(10, 10, 150, 40),
            PdfRecognizedFieldKind.DropDown, 1, "country",
            suggestedOptions: ["North", "South"], suggestedMultiSelect: true));
        Assert.Throws<ArgumentException>(() => new PdfFormFieldProposal(
            "regions", 0, new PdfContentBounds(10, 10, 150, 80),
            PdfRecognizedFieldKind.ListBox, 1, "regions",
            suggestedOptions: ["North", "South"], suggestedMultiSelect: true,
            suggestedSelectedValues: ["Missing"]));
    }

    [Fact]
    public void ReviewedRadioOptionsPersistAsOneGroup()
    {
        PdfDocument document = PdfDocument.Open(new PdfDocumentBuilder().AddBlankPage(300, 300).Build());
        var review = new PdfFormRecognitionReview([
            new("basic", 0, new PdfContentBounds(10, 10, 30, 30),
                PdfRecognizedFieldKind.RadioButton, 1, "plan", suggestedValue: "Basic",
                suggestedChecked: true),
            new("pro", 0, new PdfContentBounds(10, 40, 30, 60),
                PdfRecognizedFieldKind.RadioButton, 1, "plan", suggestedValue: "Pro",
                suggestedDefaultChecked: true)])
            .Accept("basic", tooltip: "Plan")
            .Accept("pro");

        PdfDocument reopened = PdfDocument.Open(review.ApplyAccepted(document));
        IReadOnlyList<PdfFormWidgetInfo> widgets = PdfFormWidgetReader.ReadPage(reopened, 0);

        Assert.Equal(2, widgets.Count);
        Assert.All(widgets, widget =>
        {
            Assert.Equal("plan", widget.FieldName);
            Assert.Equal(PdfFormFieldKind.Button, widget.FieldKind);
        });
        Assert.Equal(["/Basic", "/Pro"], widgets.Select(widget => widget.OnValue).Order());
        Assert.All(widgets, widget => Assert.Equal("/Basic", widget.Value));
        Assert.All(widgets, widget => Assert.Equal("/Pro", widget.DefaultValue));
    }

    [Fact]
    public void ReviewedPushButtonActionsPersistWithoutScriptExecution()
    {
        PdfDocument document = PdfDocument.Open(new PdfDocumentBuilder()
            .AddBlankPage(300, 300).AddBlankPage(300, 300).Build());
        var review = new PdfFormRecognitionReview([
            new PdfFormFieldProposal("website", 0,
                new PdfContentBounds(10, 10, 130, 34),
                PdfRecognizedFieldKind.PushButton, 1, "website",
                suggestedValue: "Open website"),
            new PdfFormFieldProposal("next", 0,
                new PdfContentBounds(10, 50, 130, 74),
                PdfRecognizedFieldKind.PushButton, 1, "next",
                suggestedValue: "Next page")])
            .Accept("website", alignment: PdfTextFieldAlignment.Center,
                pushButtonAction: new PdfRecognizedPushButtonAction(
                    PdfRecognizedPushButtonActionKind.Uri,
                    target: "https://example.com"))
            .Accept("next", pushButtonAction: new PdfRecognizedPushButtonAction(
                PdfRecognizedPushButtonActionKind.Page, pageIndex: 1));

        PdfDocument reopened = PdfDocument.Open(review.ApplyAccepted(document));
        IReadOnlyList<PdfFormWidgetInfo> widgets = PdfFormWidgetReader.ReadPage(reopened, 0);

        Assert.Equal(2, widgets.Count);
        Assert.All(widgets, widget => Assert.True(widget.HasAction));
        Assert.All(widgets, widget => Assert.Equal(PdfFormFieldKind.Button, widget.FieldKind));
        Assert.Throws<ArgumentException>(() => new PdfRecognizedPushButtonAction(
            PdfRecognizedPushButtonActionKind.Page, target: "bad", pageIndex: 1));
        Assert.Throws<ArgumentException>(() => new PdfRecognizedPushButtonAction(
            PdfRecognizedPushButtonActionKind.Uri));
        Assert.Throws<ArgumentException>(() => new PdfRecognizedPushButtonAction(
            PdfRecognizedPushButtonActionKind.Uri, "https://example.com",
            fields: ["name"]));
    }

    [Fact]
    public void ApplyRejectsIncompleteRadioGroupsBeforeChangingDocument()
    {
        PdfDocument document = PdfDocument.Open(new PdfDocumentBuilder().AddBlankPage().Build());
        var review = new PdfFormRecognitionReview([
            new PdfFormFieldProposal("only", 0, new PdfContentBounds(0, 0, 20, 20),
                PdfRecognizedFieldKind.RadioButton, 1, "choice", suggestedValue: "Only")])
            .Accept("only");

        NotSupportedException error = Assert.Throws<NotSupportedException>(
            () => review.ApplyAccepted(document));

        Assert.Contains("at least two unique options", error.Message);

        var ambiguous = new PdfFormRecognitionReview([
            new PdfFormFieldProposal("a", 0, new PdfContentBounds(0, 0, 20, 20),
                PdfRecognizedFieldKind.RadioButton, 1, "choice", suggestedValue: "A",
                suggestedChecked: true),
            new PdfFormFieldProposal("b", 0, new PdfContentBounds(30, 0, 50, 20),
                PdfRecognizedFieldKind.RadioButton, 1, "choice", suggestedValue: "B",
                suggestedChecked: true)])
            .Accept("a").Accept("b");
        Assert.Throws<NotSupportedException>(() => ambiguous.ApplyAccepted(document));
    }

    [Fact]
    public void ApplyRejectsAcceptedKindsThatNeedMoreAuthoringChoices()
    {
        PdfDocument document = PdfDocument.Open(new PdfDocumentBuilder().AddBlankPage().Build());
        var review = new PdfFormRecognitionReview([
            new PdfFormFieldProposal("choice", 0, new PdfContentBounds(0, 0, 100, 20),
                PdfRecognizedFieldKind.DropDown, 1, "choice")]).Accept("choice");

        NotSupportedException error = Assert.Throws<NotSupportedException>(
            () => review.ApplyAccepted(document));

        Assert.Contains("additional authoring choices", error.Message);
    }

    private static string[] Names(double width, double height, (double X, double Y, double W, double H)[] boxes,
        params (string Text, double X, double Y, double Size)[] texts)
    {
        var content = new PdfContentStreamBuilder();
        foreach (var box in boxes) content.Rectangle(box.X, box.Y, box.W, box.H).Stroke();
        foreach (var text in texts)
            content.BeginText().SetFont(PdfStandardFont.Helvetica, text.Size)
                .MoveText(text.X, text.Y).ShowLatin1Text(text.Text).EndText();
        return [.. PdfFormRecognizer.Recognize(PdfDocument.Open(
            new PdfDocumentBuilder().AddPage(width, height, content).Build())).Proposals.Select(item => item.SuggestedName)];
    }

    [Fact]
    public void ALabelBesideAFieldWinsOverAHeadingAboveIt() =>
        Assert.Equal(["full_name", "department"], Names(400, 300,
            [(100, 200, 160, 20), (100, 170, 160, 20)],
            ("New hire form", 60, 230, 20), ("Full name:", 20, 206, 12), ("Department:", 20, 176, 12)));

    [Fact]
    public void SideBySideCheckBoxesEachKeepTheirOwnLabel()
    {
        Assert.Equal(["laptop_issued", "badge_activated"], Names(400, 100,
            [(20, 50, 12, 12), (125, 50, 12, 12)],
            ("Laptop issued", 36, 52, 12), ("Badge activated", 141, 52, 12)));
        // With the words in front of the boxes, nothing follows the last one.
        Assert.Equal(["yes", "no"], Names(400, 100,
            [(50, 50, 12, 12), (100, 50, 12, 12)], ("Yes", 26, 52, 12), ("No", 80, 52, 12)));
        // A question in front of the boxes isn't the first one's label.
        Assert.Equal(["laptop", "badge"], Names(400, 100,
            [(70, 50, 12, 12), (130, 50, 12, 12)],
            ("Issued:", 26, 52, 12), ("Laptop", 86, 52, 12), ("Badge", 146, 52, 12)));
    }

    [Fact]
    public void SideBySideFieldsEachKeepTheirOwnLabel() =>
        Assert.Equal(["name", "date"], Names(500, 100,
            [(60, 50, 150, 20), (260, 50, 100, 20)], ("Name:", 20, 56, 12), ("Date:", 220, 56, 12)));

    [Fact]
    public void ALabelInItsOwnTableCellStillNamesTheNextCell() =>
        Assert.Equal(["field_1_1", "city"], Names(400, 100,
            [(20, 50, 60, 20), (80, 50, 150, 20)], ("City", 30, 56, 12)));

    [Fact]
    public void TheJsonReportSaysItsChoicesInWordsTooAndWhetherTheFieldsCanBeAdded()
    {
        var style = new PdfFormFieldAppearanceStyle { BorderStyle = PdfFormFieldBorderStyle.Dashed };
        var review = new PdfFormRecognitionReview([new PdfFormFieldProposal("a", 0, new PdfContentBounds(0, 0.5, 20, 20),
            PdfRecognizedFieldKind.CheckBox, 0.95, "a", suggestedAppearanceStyle: style)]);

        using JsonDocument json = JsonDocument.Parse(review.ToJson(indented: true));

        Assert.False(json.RootElement.GetProperty("isReadyToApply").GetBoolean());
        Assert.True(json.RootElement.GetProperty("canAddFields").GetBoolean());
        JsonElement proposal = json.RootElement.GetProperty("proposals")[0];
        Assert.Equal(1, proposal.GetProperty("kind").GetInt32());
        Assert.Equal("checkBox", proposal.GetProperty("kindName").GetString());
        Assert.Equal("proposed", proposal.GetProperty("statusName").GetString());
        Assert.Equal("left", proposal.GetProperty("suggestedAlignmentName").GetString());
        Assert.Equal("visible", proposal.GetProperty("suggestedVisibilityName").GetString());
        Assert.Equal("dashed", proposal.GetProperty("suggestedAppearanceStyle").GetProperty("borderStyleName").GetString());
        Assert.Equal(0.95, proposal.GetProperty("confidence").GetDouble());
        Assert.Contains("Can be added: yes", review.ToText());
    }

    private static PdfFormFieldProposal Proposal(string id, int page, double confidence) =>
        new(id, page, new PdfContentBounds(0, 0, 100, 20),
            PdfRecognizedFieldKind.Text, confidence, id);
}
