using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Fonts;
using KillerPdf.Engine.Rendering;
using KillerPdf.Engine.Signing;
using KillerPDF.Services.Signing;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>What the signer sees while placing a visible signature is what the signed file shows.</summary>
public sealed class SignatureFaceTests
{
    private static readonly SignatureHand Pen = new(100, 50, content => content.SetStrokeRgb(0, 0, 1).SetLineWidth(8)
        .MoveTo(10, 10).LineTo(90, 40).Stroke());

    private static VisibleLook Look(string text, double size = 10, SignatureHand? hand = null) =>
        new(text, size, KillerPDF.Services.PdfEngineBurn.FontFor, hand);

    private static byte[] Page(int rotation, bool offset)
    {
        var editor = new KillerPdf.Engine.Editing.PdfIncrementalPageEditor(
            PdfDocument.Open(new PdfDocumentBuilder().AddBlankPage(400, 300).Build())).SetRotation(0, rotation);
        return (offset ? editor.SetMediaBox(0, -50, 30, 400, 300) : editor).Build();
    }

    private static byte[] Sign(byte[] source, PdfSigner.VisibleSignatureInfo visible)
    {
        using RSA key = RSA.Create(2048);
        using X509Certificate2 certificate = new CertificateRequest("CN=Placed Signer", key, HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1).CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(1));
        string directory = Path.Combine(Path.GetTempPath(), $"killerpdf-sign-face-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            string input = Path.Combine(directory, "in.pdf"), output = Path.Combine(directory, "out.pdf");
            File.WriteAllBytes(input, source);
            PdfSigner.Sign(input, output, certificate, new PdfSigner.SignInfo("", "", "", visible));
            return File.ReadAllBytes(output);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    /// <summary>One font can't write Chinese and Hebrew together, none has a private letter, and a tab is a space.</summary>
    [Theory]
    [InlineData("\u4E2D \u05D0", "? \u05D0")]
    [InlineData("A\U000F0000B", "A?B")]
    [InlineData("A\tB", "A B")]
    public void ALetterNoFontHasIsAQuestionMarkAndNotAnError(string typed, string shown)
    {
        var picture = SignatureFace.Picture(300, 60, Look(typed, 12), 600);

        Assert.Equal(SignatureFace.Picture(300, 60, Look(shown, 12), 600).Pixels.ToArray(), picture.Pixels.ToArray());
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(90, false)]
    [InlineData(180, false)]
    [InlineData(270, false)]
    [InlineData(0, true)]
    [InlineData(90, true)]
    public void TheSignedPageShowsThePictureInItsPlace(int rotation, bool offset)
    {
        byte[] source = Page(rotation, offset);
        var page = PdfPageInformation.Read(PdfDocument.Open(source))[0];
        var look = Look("Signed by Somebody\nReason: Approved", 12, Pen);
        var part = new SignaturePart(40, 60, 180, 70);
        var form = SignatureFace.Form(page, part, look);
        var (left, bottom, width, height) = SignatureFace.OnPage(page, part);

        PdfDocument signed = PdfDocument.Open(Sign(source, new PdfSigner.VisibleSignatureInfo(0, left, bottom, width, height, 12, "", form)));

        var signature = Assert.Single(PdfSignatureReader.Read(signed));
        Assert.True(PdfSignatureVerifier.VerifyIntegrity(signed, signature).IsCryptographicallyValid);
        var (across, down) = SignatureFace.Shown(page);
        Assert.Equal(rotation is 90 or 270 ? (300d, 400d) : (400d, 300d), (across, down));
        var shown = new PdfPageRenderer(signed).Render(0, new PdfRenderOptions((int)across * 2, (int)down * 2));
        var picture = SignatureFace.Picture(180, 70, look, 360);
        Assert.Equal((360, 140), (picture.Width, picture.Height));
        // Dark or blue where the picture is, paper where it isn't, and paper all around it.
        double apart = 0, ink = 0;
        for (int y = 0; y < shown.Height; y++)
            for (int x = 0; x < shown.Width; x++)
            {
                int there = shown.Pixels.Span[(y * shown.Width + x) * 4 + 2];
                bool inside = x >= 80 && x < 440 && y >= 120 && y < 260;
                int wanted = inside ? picture.Pixels.Span[((y - 120) * 360 + x - 80) * 4 + 2] : 255;
                apart += Math.Abs(there - wanted);
                ink += 255 - wanted;
            }
        Assert.True(ink > 100_000, $"The picture is empty: {ink}");
        Assert.True(apart < ink * 0.25, $"{apart} apart of {ink}");
    }

    [Theory]
    [InlineData("חתום על ידי שרה")]
    [InlineData("签署人 王小明")]
    [InlineData("Подписал Иван")]
    [InlineData("Podpisał Łukasz Żółć")]
    public void NamesInEveryScriptAreReal(string text)
    {
        string read = PdfStructuredExport.ToPlainText(SignatureFace.Document(240, 84, Look(text)));
        foreach (char letter in text.Where(char.IsLetter)) Assert.Contains(letter, read);
    }

    [Fact]
    public void ALongTextGetsSmallerInsteadOfLosingLines()
    {
        string text = "Digitally signed by An Extraordinarily Long Company Name Limited, Department Of Everything\n"
            + "Date: 2026-01-02 03:04\nReason: Approved\nLocation: Last";
        string read = PdfStructuredExport.ToPlainText(SignatureFace.Document(120, 40, Look(text, 14)));
        foreach (string word in new[] { "Everything", "Approved", "Last" }) Assert.Contains(word, read, StringComparison.Ordinal);
        // The last line is inside the box: without its word the picture is another one.
        byte[] Seen(string shown) => SignatureFace.Picture(120, 40, Look(shown, 14), 480).Pixels.ToArray();
        Assert.False(Seen(text).AsSpan().SequenceEqual(Seen(text.Replace("Last", "----"))));
    }

    [Theory]
    [InlineData("By {name}\nDate: {date}\nReason: {reason}\nLocation: {location}", "", " ", "By Ann\nDate: today")]
    [InlineData("By {name}\nReason: {reason}\nLocation: {location}", "Approved", null, "By Ann\nReason: Approved")]
    [InlineData("理由：{reason}\nMotif : {reason}\n{location}\nBy {name}", null, null, "By Ann")]
    [InlineData("Approved in {location}\nReason: {reason} by {name}\nReason: none {reason}", null, null, "Approved in\nReason:  by Ann\nReason: none")]
    [InlineData("Note:\n\nBy {NAME}", null, null, "Note:\n\nBy Ann")]
    [InlineData("Reason: {reason}", "{name}", null, "Reason: {name}")]
    [InlineData("Reason: {reason}", null, null, "")]
    public void ALineWithNothingButItsLabelIsLeftOut(string template, string? reason, string? location, string shown) =>
        Assert.Equal(shown, SignatureFace.Words(template, "Ann", "today", reason, location));

    [Fact]
    public void AHandwrittenSignatureNeedsNoWords()
    {
        var picture = SignatureFace.Picture(200, 80, Look("", 10, Pen), 200);
        int blue = 0;
        byte[] pixels = picture.Pixels.ToArray();
        for (int i = 0; i < pixels.Length; i += 4)
            if (pixels[i] > 200 && pixels[i + 2] < 80) blue++;
        Assert.True(blue > 300, blue.ToString());
    }

    [Fact]
    public void TheBoxStaysOnThePageAndIsNeverTooSmall()
    {
        var page = PdfPageInformation.Read(PdfDocument.Open(Page(0, false)))[0];
        Assert.Equal(new SignaturePart(328, 264, 72, 36), SignatureFace.Keep(page, new SignaturePart(900, 900, 5, 5)));
        Assert.Equal(new SignaturePart(0, 0, 400, 300), SignatureFace.Keep(page, new SignaturePart(-20, -20, 900, 900)));
        Assert.Equal(new SignaturePart(164, 36, 200, 60), SignatureFace.Corner(page, right: true, top: true, 200, 60));
        Assert.Equal(new SignaturePart(36, 204, 200, 60), SignatureFace.Corner(page, right: false, top: false, 200, 60));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void APlaceOnThePageComesBackAsItWas(int rotation)
    {
        var page = PdfPageInformation.Read(PdfDocument.Open(Page(rotation, true)))[0];
        var (left, bottom, width, height) = SignatureFace.OnPage(page, new SignaturePart(40, 60, 100, 50));
        var back = SignatureFace.PartOf(page, left, bottom, width, height);
        Assert.Equal((40, 60, 100, 50), (Math.Round(back.X, 6), Math.Round(back.Y, 6), Math.Round(back.Width, 6), Math.Round(back.Height, 6)));
    }

    // A certified document takes the signature in its own field, wherever the signer would like it.
    [Fact]
    public void ACertifiedDocumentSaysWhereItsFieldIs()
    {
        byte[] source = new PdfDocumentBuilder().AddBlankPage(200, 300).AddBlankPage(200, 300)
            .AddSignatureField(1, "approval", 20, 30, 120, 40).Build();
        Assert.Null(SigningChoices.Read(PdfDocument.Open(source)).Field);
        PdfDocument certified = PdfDocument.Open(PdfDetachedSignatureWriter.Sign(PdfDocument.Open(source), _ => [1], new PdfSignatureOptions
        {
            FieldName = "Signature1", ReservedSignatureSize = 16,
            CertificationPermission = PdfSignatureCertificationPermission.FormFillingAndSignatures
        }));
        var choices = SigningChoices.Read(certified);
        Assert.True(choices.CanSign);
        Assert.Equal(new SigningField(1, 20, 30, 120, 40), choices.Field);
    }
}
