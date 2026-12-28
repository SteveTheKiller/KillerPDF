using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;
using KillerPdf.Engine.Objects;
using KillerPdf.Engine.Signing;
using KillerPdf.Engine.Writing;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>
/// What an edit takes out of a PDF is not left behind in the finished file, where another program could read it.
/// Every test searches the file's bytes and every stream in it that unpacks.
/// </summary>
public sealed class RemovedContentTests : IDisposable
{
    private const string Old = "GONEMARKER";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "killerpdf-removed-" + Guid.NewGuid().ToString("N"));

    public RemovedContentTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AChangedPropertyLeavesNothingOfTheOldOne(bool packed)
    {
        byte[] source = Titled(new PdfDocumentMetadata { Title = Old + "1", Author = Old + "2", Subject = Old + "3", Keywords = Old + "4", Creator = Old + "5" });
        if (packed) source = Packed(source);
        Assert.True(Holds(source, Old), "The fixture has to hold the old values.");

        string path = Change(source, new PdfDocumentMetadata { Title = "New title" });

        byte[] saved = File.ReadAllBytes(path);
        Assert.False(Holds(saved, Old));
        PdfDocumentInformation info = PdfDocumentInformation.Read(PdfDocument.Open(saved));
        Assert.Equal("New title", info.Title);
        Assert.True(string.IsNullOrEmpty(info.Author));
        Assert.Equal(1, info.PageCount);
    }

    [Fact]
    public void AnEarlierRevisionOfAPropertyGoesToo()
    {
        byte[] first = Titled(new PdfDocumentMetadata { Author = Old });
        byte[] second = new PdfIncrementalPageEditor(PdfDocument.Open(first)).SetMetadata(new PdfDocumentMetadata { Author = "Second" }).Build();
        Assert.True(Holds(second, Old), "The fixture has to hold the old value in its first revision.");

        Assert.False(Holds(File.ReadAllBytes(Change(second, new PdfDocumentMetadata { Author = "Third" })), Old));
    }

    // Many programs write references to objects that aren't in the file. The strict rewrite refuses those.
    [Fact]
    public void AFileWithAReferenceToNothingLosesTheOldPropertyToo()
    {
        byte[] source = Encoding.Latin1.GetBytes(Raw("/Author (" + Old + ")", "/Outlines 99 0 R"));

        string path = Change(source, new PdfDocumentMetadata { Author = "New" });

        Assert.False(Holds(File.ReadAllBytes(path), Old));
        Assert.Equal("New", PdfDocumentInformation.Read(PdfDocument.Open(File.ReadAllBytes(path))).Author);
    }

    // The rewrite would break the signature, so a signed file keeps its first bytes, and the caller is told.
    [Fact]
    public void ASignedFileKeepsItsSignedBytes()
    {
        byte[] signed = Signed();

        string path = Change(signed, new PdfDocumentMetadata { Author = "New" });

        byte[] saved = File.ReadAllBytes(path);
        Assert.True(saved.AsSpan(0, signed.Length).SequenceEqual(signed));
        Assert.Equal("New", PdfDocumentInformation.Read(PdfDocument.Open(saved)).Author);
    }

    // The window asks before it saves a changed signed file, and that save takes the signature away.
    [Fact]
    public void OnceASaveTakesTheSignatureAwayTheOldPropertyGoesToo()
    {
        string path = Change(Signed(), new PdfDocumentMetadata { Author = "New" });

        PdfEngineIntegration.ClearInvalidatedSignatures(path);

        Assert.False(Holds(File.ReadAllBytes(path), Old));
        Assert.Equal("New", PdfDocumentInformation.Read(PdfDocument.Open(File.ReadAllBytes(path))).Author);
    }

    public static TheoryData<string, bool> Edits
    {
        get
        {
            var data = new TheoryData<string, bool>();
            foreach (string kind in new[] { "attachment", "field", "field value", "imported value", "bookmark", "comment", "comment text", "page",
                "picture", "shared picture", "line of text", "layer name", "link", "measurement", "flattened form", "replaced page" })
                foreach (bool packed in new[] { false, true }) data.Add(kind, packed);
            return data;
        }
    }

    // Every edit goes through the call the window and the command line both use.
    [Theory]
    [MemberData(nameof(Edits))]
    public void WhatAnEditTakesOutIsNotInTheFinishedFile(string kind, bool packed)
    {
        (byte[] source, Action<string> edit) = Case(kind);
        if (packed) source = Packed(source);
        Assert.True(Holds(source, Old), "The fixture has to hold what the edit takes out.");
        string path = Write(source);

        Assert.NotEqual(PdfRemovalOutcome.StillInside, PdfEngineIntegration.EditWorkingCopy(path, _ => { }, edit));

        byte[] saved = File.ReadAllBytes(path);
        Assert.False(Holds(saved, Old), "The finished file still holds it.");
        Assert.True(saved.Length <= source.Length * 1.15 + 600, $"{source.Length} bytes became {saved.Length}.");
        Assert.NotEmpty(PdfPageInformation.Read(PdfDocument.Open(saved)));
    }

    // Opening a file lifts its text boxes out so they can be edited, and saving writes the ones still there.
    [Fact]
    public void ALiftedTextBoxIsNotInTheCopyItWasLiftedFrom()
    {
        string path = Write(new PdfDocumentBuilder().AddBlankPage(200, 200).Build());
        PdfEngineBurn.Burn(path, new Dictionary<int, List<PageAnnotation>>
        {
            [0] = [new TextAnnotation { PageIndex = 0, Position = new System.Windows.Point(10, 10), Width = 120, Height = 30,
                Content = Old, FontName = "Segoe UI", FontSize = 12 }]
        }, new Dictionary<int, (int w, int h)> { [0] = (200, 200) });
        Assert.True(Holds(File.ReadAllBytes(path), Old));

        OverlayExtraction lifted = PdfOverlayAnnotations.TakeEditableTail(File.ReadAllBytes(path));

        Assert.Single(lifted.Records);
        Assert.False(Holds(lifted.Bytes, Old));
    }

    [Fact]
    public void ASignedFileKeepsWhatWasDeletedAndTheCallerIsTold()
    {
        byte[] signed = PdfDetachedSignatureWriter.Sign(PdfDocument.Open(Case("bookmark").Source),
            _ => [0x30, 0x00], new PdfSignatureOptions { ReservedSignatureSize = 16 });
        string path = Write(signed);

        Assert.Equal(PdfRemovalOutcome.StillInside, PdfEngineIntegration.EditWorkingCopy(path, _ => { }, Case("bookmark").Edit));

        Assert.True(File.ReadAllBytes(path).AsSpan(0, signed.Length).SequenceEqual(signed));
        Assert.True(PdfEngineIntegration.SaveDropsRemovedContent(path));
        PdfEngineIntegration.ClearInvalidatedSignatures(path);
        Assert.False(Holds(File.ReadAllBytes(path), Old));
    }

    private static (byte[] Source, Action<string> Edit) Case(string kind)
    {
        PdfIncrementalPageEditor Pages() => new(PdfDocument.Open(new PdfDocumentBuilder().AddBlankPage().AddBlankPage().Build()));
        static PdfDocument Read(string path) => PdfDocument.Open(File.ReadAllBytes(path));
        static PdfContentStreamBuilder Words(string text) => new PdfContentStreamBuilder().BeginText()
            .SetFont(PdfStandardFont.Helvetica, 12).MoveText(20, 100).ShowLatin1Text(text).EndText();
        // The marker is the picture's own pixels: thirty bytes, ten pixels.
        PdfImage picture = PdfImage.FromRgb(10, 1, Encoding.ASCII.GetBytes((Old + Old + Old)[..30]));
        void RemovePicture(string path)
        {
            PdfDocument document = Read(path);
            File.WriteAllBytes(path, PdfImagePlacementEditor.Remove(document, new PdfPageContentReader(document).ReadImagePlacements(0)[0]));
        }
        byte[] Commented(string text) => new PdfIncrementalAnnotationEditor(PdfDocument.Open(Pages().AddBlankPage().Build())).AddTextNote(0, 50, 50, text).Build();
        byte[] Field() => Pages().AddTextField(0, "f", 20, 200, 200, 20, Old, defaultValue: "").Build();

        switch (kind)
        {
            case "attachment":
                return (Pages().AddAttachment("a.txt", Encoding.ASCII.GetBytes("x " + Old)).Build(), path =>
                    PdfEngineIntegration.ApplyAttachmentEdits(path, [.. PdfAttachmentReader.Read(Read(path)).Select(item => new PdfEngineIntegration.AttachmentEditorItem(
                        item.FileName, item.FileName, item.Description, item.MimeType, item.Relationship, 0, Remove: true, item.AttachmentKey))]));
            case "field":
                return (Field(), path => PdfEngineIntegration.RemoveFormField(path, "f"));
            case "field value":
                return (Field(), path => File.WriteAllBytes(path, new PdfIncrementalPageEditor(Read(path)).SetTextFieldValue("f", "new").Build()));
            case "imported value":
                return (Field(), path => PdfEngineIntegration.ApplyFormData(path, new PdfFormDataSet { Fields = [new PdfFormDataField { Name = "f", Values = ["new"] }] }));
            case "bookmark":
                return (Pages().AddBookmark(Old, 0).AddBookmark("kept", 1).Build(),
                    path => PdfEngineIntegration.ReplaceBookmarks(path, [.. PdfBookmarkReader.Read(Read(path)).Skip(1)]));
            case "comment":
                return (Commented(Old), path => PdfEngineIntegration.ApplyCommentEdits(path, [new CommentRemoval(PdfCommentReader.Read(Read(path))[0])], null));
            case "comment text":
                return (Commented(Old), path => PdfEngineIntegration.ApplyCommentEdits(path, [new CommentTextEdit(PdfCommentReader.Read(Read(path))[0], "new")], null));
            case "page":
                byte[] two = new PdfDocumentBuilder().AddBlankPage().AddPage(200, 200, Words(Old)).Build();
                return (new PdfIncrementalPageEditor(PdfDocument.Open(two)).AddBookmark("To it", 1).AddTextField(1, "f", 20, 20, 100, 20, Old).Build(),
                    path => PdfEngineIntegration.RemovePages(path, [1]));
            case "replaced page":
                return (new PdfDocumentBuilder().AddBlankPage().AddPage(200, 200, Words(Old)).Build(), path =>
                {
                    string other = path + ".other.pdf";
                    File.WriteAllBytes(other, new PdfDocumentBuilder().AddPage(200, 200, Words("new")).Build());
                    PdfEngineIntegration.ReplacePage(path, 1, other);
                });
            case "picture":
                return (new PdfDocumentBuilder().AddPage(200, 200, new PdfContentStreamBuilder().DrawImage(picture, 10, 10, 50, 50)).Build(), RemovePicture);
            case "shared picture":
                return (WithOneResourceList(picture), RemovePicture);
            case "line of text":
                return (new PdfDocumentBuilder().AddPage(200, 200, Words(Old)).Build(),
                    path => Assert.Empty(PdfEngineIntegration.ReplaceTextLines(path,
                        [new PdfTextLineEdit(0, new PdfContentBounds(0, 90, 200, 120), "new")])));
            case "layer name":
                return (PdfOptionalContentEditor.AddGroup(PdfDocument.Open(Pages().AddBlankPage().Build()), Old), path =>
                {
                    PdfOptionalContentGroupInfo layer = PdfOptionalContentReader.Read(Read(path)).Groups[0];
                    PdfEngineIntegration.ApplyLayerEdits(path, [new PdfEngineIntegration.LayerEdit(layer.ObjectNumber, "new", true, false)]);
                });
            case "link":
                return (new PdfIncrementalAnnotationEditor(PdfDocument.Open(Pages().AddBlankPage().Build())).AddUriLink(0, 10, 10, 50, 20, "https://example.com/" + Old).Build(),
                    path => PdfEngineIntegration.RemoveAnnotation(path, 0, 0));
            case "measurement":
                return (new PdfIncrementalAnnotationEditor(PdfDocument.Open(Pages().AddBlankPage().Build())).AddLine(0, new PdfPoint(10, 10), new PdfPoint(90, 10),
                    new PdfRgbColor(1, 0, 0), 1, 1, Old, measurement: new PdfMeasurementProfile("1 in = 10 ft", 10.0 / 72, "ft", 2)).Build(), path =>
                {
                    string lifted = path + ".lifted.pdf";
                    Assert.Equal(1, PdfEngineIntegration.RemoveMeasurements(path, lifted));
                    File.Copy(lifted, path, true);
                });
            default:
                return (Pages().AddTextField(0, "f", 20, 200, 200, 20, "shown", fieldMetadata: new PdfFormFieldMetadata { Tooltip = Old }).Build(),
                    path => File.WriteAllBytes(path, PdfFormFlattener.Flatten(Read(path))));
        }
    }

    // Two pages that share one list of pictures, as some programs write it. The second page draws none of them.
    private static byte[] WithOneResourceList(PdfImage picture)
    {
        PdfDocument document = PdfDocument.Open(new PdfDocumentBuilder().AddPage(200, 200, new PdfContentStreamBuilder().DrawImage(picture, 10, 10, 50, 50))
            .AddBlankPage().Build());
        PdfName resources = new("Resources"u8), mediaBox = new("MediaBox"u8), images = new("XObject"u8);
        var pages = document.CrossReferences.Keys.Where(number => number > 0)
            .Select(number => (Number: number, Page: document.Resolve(number) as PdfDictionary))
            .Where(item => item.Page is not null && item.Page.ContainsKey(mediaBox) && item.Page.ContainsKey(resources)).ToArray();
        Assert.Equal(2, pages.Length);
        var update = new PdfIncrementalUpdateBuilder(document);
        PdfIndirectReference shared = update.AddObject(pages.Select(item => item.Page![resources])
            .First(value => value is PdfDictionary dictionary && dictionary.ContainsKey(images)));
        foreach ((int number, PdfDictionary? page) in pages)
            update.ReplaceObject(number, new PdfDictionary(page!.Where(entry => !entry.Key.Equals(resources))
                .Append(new KeyValuePair<PdfName, PdfObject>(resources, shared))));
        return PdfRevisionConsolidation.Consolidate(update.Build());
    }

    private string Write(byte[] source)
    {
        string path = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".pdf");
        File.WriteAllBytes(path, source);
        return path;
    }

    private string Change(byte[] source, PdfDocumentMetadata edited)
    {
        string path = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".pdf");
        File.WriteAllBytes(path, source);
        PdfDocumentInformation info = PdfDocumentInformation.Read(PdfDocument.Open(source));
        PdfEngineIntegration.ApplyDocumentMetadata(path, PdfEngineIntegration.CompleteDocumentMetadata(info, edited));
        return path;
    }

    private static byte[] Titled(PdfDocumentMetadata metadata) => new PdfDocumentBuilder().AddBlankPage().SetMetadata(metadata).Build();

    private static byte[] Signed() => PdfDetachedSignatureWriter.Sign(PdfDocument.Open(Titled(new PdfDocumentMetadata { Author = Old })),
        _ => [0x30, 0x00], new PdfSignatureOptions { ReservedSignatureSize = 16 });

    private static byte[] Packed(byte[] source) => PdfDocumentWriter.Write(PdfDocument.Open(source), new PdfDocumentWriteOptions
    {
        CrossReferenceFormat = PdfCrossReferenceFormat.Stream, UseObjectStreams = true, CompressStructuralStreams = true
    });

    private static string Raw(string info, string catalogExtra)
    {
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R " + catalogExtra + " >>", "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] >>", "<< " + info + " >>"
        ];
        var text = new StringBuilder("%PDF-1.7\n");
        var table = new StringBuilder("0000000000 65535 f \n");
        for (int index = 0; index < objects.Length; index++)
        {
            table.Append($"{text.Length:0000000000} 00000 n \n");
            text.Append($"{index + 1} 0 obj\n{objects[index]}\nendobj\n");
        }
        int xref = text.Length;
        return text.Append($"xref\n0 {objects.Length + 1}\n{table}trailer\n<< /Size {objects.Length + 1} /Root 1 0 R /Info 4 0 R >>\nstartxref\n{xref}\n%%EOF\n").ToString();
    }

    internal static bool Holds(byte[] file, string word) => FileContent.Holds(file, word);
}
