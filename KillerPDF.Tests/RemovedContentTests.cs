using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;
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

    /// <summary>The word in the raw bytes or in any stream that unpacks, in one and two byte letters or in hex.</summary>
    internal static bool Holds(byte[] file, string word)
    {
        byte[] wide = Encoding.BigEndianUnicode.GetBytes(word);
        byte[][] forms = [Encoding.Latin1.GetBytes(word), wide, Encoding.ASCII.GetBytes(Convert.ToHexString(wide)),
            Encoding.ASCII.GetBytes(Convert.ToHexString(Encoding.Latin1.GetBytes(word)))];
        if (In(file)) return true;
        for (int at = 0; ;)
        {
            int next = file.AsSpan(at).IndexOf("stream"u8);
            if (next < 0) return false;
            at += next + "stream".Length;
            int start = at;
            while (start < file.Length && file[start] is (byte)'\r' or (byte)'\n') start++;
            using var plain = new MemoryStream();
            try
            {
                using var packed = new ZLibStream(new MemoryStream(file, start, file.Length - start), CompressionMode.Decompress);
                packed.CopyTo(plain);
            }
            catch (InvalidDataException)
            {
                // Not a packed stream, or its end; what came out before that is searched.
            }
            if (In(plain.ToArray())) return true;
        }

        bool In(byte[] data) => Array.Exists(forms, form => data.AsSpan().IndexOf(form) >= 0);
    }
}
