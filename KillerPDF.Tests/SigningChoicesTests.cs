using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Objects;
using KillerPdf.Engine.Signing;
using KillerPdf.Engine.Writing;
using KillerPDF.Services;
using KillerPDF.Services.Signing;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>What the signing window offers for a document, and what it says when a choice is not possible.</summary>
public sealed class SigningChoicesTests
{
    [Fact]
    public void AnUnsignedDocumentTakesEveryKind()
    {
        var choices = Choices(Document());

        Assert.True(choices.CanSign);
        Assert.True(choices.CanCertify);
        Assert.Empty(choices.Notes(SigningKind.Regular, locks: false));
    }

    [Theory]
    [InlineData(false, "Sign_NoFieldNote")]
    [InlineData(true, "Sign_FieldNote")]
    public void CertifyingSaysWhetherAnybodyCanSignAfterwards(bool emptyField, string note)
    {
        var choices = Choices(Document(emptyField));

        Assert.Equal([note], choices.Notes(SigningKind.CertifyForms, locks: false));
        Assert.Equal([note], choices.Notes(SigningKind.CertifyComments, locks: false));
        Assert.Equal(["Sign_ClosedNote"], choices.Notes(SigningKind.CertifyNoChanges, locks: false));
    }

    [Fact]
    public void ALockSaysThatNobodyCanSignAfterwards() =>
        Assert.Equal(["Sign_ClosedNote"], Choices(Document()).Notes(SigningKind.Regular, locks: true));

    [Fact]
    public void ASignedDocumentCannotBeCertifiedAndSaysWhy()
    {
        var choices = Choices(Signed(Document(), SigningKind.Regular));

        Assert.True(choices.CanSign);
        Assert.False(choices.CanCertify);
        Assert.Equal(["Sign_AlreadySigned"], choices.Notes(SigningKind.Regular, locks: false));
        Assert.Equal(["Sign_AlreadySigned", "Sign_ClosedNote"], choices.Notes(SigningKind.Regular, locks: true));
    }

    [Fact]
    public void ACertifiedDocumentTakesAnotherSignatureOnlyInAnEmptyField()
    {
        var withField = Choices(Signed(Document(emptyField: true), SigningKind.CertifyForms));
        var without = Choices(Signed(Document(), SigningKind.CertifyForms));

        Assert.True(withField.CanSign);
        Assert.False(withField.CanCertify);
        Assert.Equal(["Sign_AlreadyCertified"], withField.Notes(SigningKind.Regular, locks: false));
        Assert.False(without.CanSign);
        Assert.Equal(["Sign_CertifiedNoField"], without.Notes(SigningKind.Regular, locks: false));
    }

    [Theory]
    [InlineData(SigningKind.CertifyNoChanges, false)]
    [InlineData(SigningKind.Regular, true)]
    public void ADocumentClosedToChangesCannotBeSigned(SigningKind kind, bool locks)
    {
        var choices = Choices(Signed(Document(emptyField: true), kind, locks));

        Assert.False(choices.CanSign);
        Assert.False(choices.CanCertify);
        Assert.Equal(["Sign_Closed"], choices.Notes(SigningKind.Regular, locks: false));
    }

    // Signing would have to draw the form's fields first, which breaks the signature already there.
    [Fact]
    public void ASignedDocumentWithAnUnfinishedFormCannotBeSigned()
    {
        var unsigned = PdfDocument.Open(WithUnfinishedForm(Document(emptyField: true)));
        byte[] signed = WithUnfinishedForm(Signed(Document(emptyField: true), SigningKind.CertifyForms));

        Assert.True(SigningChoices.Read(unsigned).CanSign);
        Assert.False(Choices(signed).CanSign);
        Assert.Equal(["Sign_FormUnfinished"], Choices(signed).Notes(SigningKind.Regular, locks: false));
        Assert.Throws<InvalidOperationException>(() => Signed(signed, SigningKind.Regular));
    }

    private static byte[] WithUnfinishedForm(byte[] file)
    {
        static PdfName Name(string text) => new(System.Text.Encoding.ASCII.GetBytes(text));
        var document = PdfDocument.Open(file);
        var root = (PdfIndirectReference)document.Trailer[Name("Root")];
        var catalog = (PdfDictionary)document.Resolve(root);
        var form = ((PdfDictionary)catalog[Name("AcroForm")]).ToDictionary(entry => entry.Key, entry => entry.Value);
        form[Name("NeedAppearances")] = new PdfBoolean(true);
        var entries = catalog.ToDictionary(entry => entry.Key, entry => entry.Value);
        entries[Name("AcroForm")] = new PdfDictionary(form);
        var update = new PdfIncrementalUpdateBuilder(document);
        update.ReplaceObject(root.ObjectNumber, new PdfDictionary(entries));
        return update.Build();
    }

    // The empty field is there for the next signer, so an author's certification never takes it.
    [Fact]
    public void CertifyingLeavesTheEmptyFieldForTheNextSigner()
    {
        byte[] certified = Signed(Document(emptyField: true), SigningKind.CertifyForms);
        byte[] approved = Signed(certified, SigningKind.Regular);

        var signatures = PdfSignatureReader.Read(PdfDocument.Open(approved));
        Assert.Equal(PdfSignatureCertificationPermission.FormFillingAndSignatures, signatures.Single(s => s.FieldName != "approval").CertificationPermission);
        Assert.True(signatures.Single(s => s.FieldName == "approval").IsSigned);
    }

    [Theory]
    [InlineData(SigningKind.CertifyNoChanges, PdfSignatureCertificationPermission.NoChanges)]
    [InlineData(SigningKind.CertifyForms, PdfSignatureCertificationPermission.FormFillingAndSignatures)]
    [InlineData(SigningKind.CertifyComments, PdfSignatureCertificationPermission.FormFillingSignaturesAndAnnotations)]
    public void EveryCertifyingKindWritesItsLevelAndStaysValid(SigningKind kind, PdfSignatureCertificationPermission level)
    {
        var document = PdfDocument.Open(Signed(Document(), kind));

        Assert.Equal(level, PdfSignatureReader.ReadCertificationPermission(document));
        Assert.True(PdfSignatureVerifier.VerifyIntegrity(document, Assert.Single(PdfSignatureReader.Read(document))).IsCryptographicallyValid);
    }

    [Fact]
    public void AChangeAfterALockShowsAsABrokenLock()
    {
        byte[] locked = Signed(Document(), SigningKind.Regular, locks: true);
        var update = new PdfIncrementalUpdateBuilder(PdfDocument.Open(locked));
        update.AddObject(new PdfInteger(1));

        string[] Status(byte[] file) => SignatureStatus.Keys(Assert.Single(PdfSignatureInspection.Inspect(PdfDocument.Open(file)).Entries));
        Assert.DoesNotContain("Str_Panel_SigLockBroken", Status(locked));
        Assert.Equal(["Str_Panel_SigLockBroken"], Status(update.Build()));
    }

    private static SigningChoices Choices(byte[] file) => SigningChoices.Read(PdfDocument.Open(file));

    private static byte[] Document(bool emptyField = false)
    {
        var builder = new PdfDocumentBuilder().AddBlankPage();
        if (emptyField) builder.AddSignatureField(0, "approval", 20, 20, 160, 40);
        return builder.Build();
    }

    private static byte[] Signed(byte[] file, SigningKind kind, bool locks = false)
    {
        using RSA key = RSA.Create(2048);
        using X509Certificate2 certificate = new CertificateRequest("CN=KillerPDF Signature Kind Test", key,
            HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            .CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(1));
        string input = Path.GetTempFileName(), output = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(input, file);
            new PdfSigner().Sign(input, output, certificate, new PdfSigner.SignInfo("", "", "", Kind: kind, Locks: locks));
            return File.ReadAllBytes(output);
        }
        finally { File.Delete(input); File.Delete(output); }
    }
}
