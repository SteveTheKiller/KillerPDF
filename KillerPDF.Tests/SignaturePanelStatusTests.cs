using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Objects;
using KillerPdf.Engine.Signing;
using KillerPdf.Engine.Writing;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

public sealed class SignaturePanelStatusTests
{
    [Fact]
    public void ANoChangesCertificationWithALaterRevisionShowsAsBroken()
    {
        string[] keys = SignatureStatus.Keys(Entry(PdfSignatureCertificationPermission.NoChanges, changeAfter: true));

        Assert.Equal(["Str_Panel_SigCertBroken"], keys);
    }

    [Fact]
    public void AFormFillingCertificationWithALaterRevisionOnlyShowsChanged()
    {
        string[] keys = SignatureStatus.Keys(Entry(PdfSignatureCertificationPermission.FormFillingAndSignatures, changeAfter: true));

        Assert.DoesNotContain("Str_Panel_SigCertBroken", keys);
        Assert.Equal("Str_Panel_SigChanged", keys[^1]);
    }

    [Fact]
    public void ANoChangesCertificationLeftAloneIsNotBroken()
    {
        string[] keys = SignatureStatus.Keys(Entry(PdfSignatureCertificationPermission.NoChanges, changeAfter: false));

        Assert.DoesNotContain("Str_Panel_SigCertBroken", keys);
        Assert.DoesNotContain("Str_Panel_SigChanged", keys);
    }

    [Fact]
    public void AnIntactSignatureFromAnUnknownIssuerIsNotCalledInvalid()
    {
        using X509Certificate2 certificate = SelfSigned(-1, 1);

        Assert.Equal(["Str_Panel_SigNotTrusted"], SignatureStatus.Keys(Checked(ReallySigned(certificate))));
    }

    [Fact]
    public void ChangedLettersMakeASignatureInvalid()
    {
        using X509Certificate2 certificate = SelfSigned(-1, 1);
        byte[] signed = ReallySigned(certificate);
        int width = signed.AsSpan().IndexOf("/MediaBox [0 0 612 792]"u8);
        Assert.True(width >= 0);
        signed[width + "/MediaBox [0 0 61".Length] = (byte)'3';

        Assert.Equal(["Str_Panel_SigInvalid"], SignatureStatus.Keys(Checked(signed)));
        Assert.Equal(["Str_Panel_SigInvalid"], SignatureStatus.Keys(Checked(signed, trusted: certificate)));
    }

    [Fact]
    public void ASignatureThatCannotBeReadIsInvalid()
    {
        Assert.Equal("Str_Panel_SigInvalid",
            SignatureStatus.Keys(Entry(PdfSignatureCertificationPermission.FormFillingAndSignatures, changeAfter: false))[0]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACertificateThatIsNotValidYetSaysSo(bool trusted)
    {
        using X509Certificate2 certificate = SelfSigned(2, 4);

        Assert.Equal(["Str_Panel_SigNotYetValid"],
            SignatureStatus.Keys(Checked(ReallySigned(certificate), trusted ? certificate : null)));
    }

    // Windows only calls a certificate revoked from a list its own store or the network has, so the
    // revocation is set on the checked signature, with the distrust that comes with it.
    [Fact]
    public void ARevokedCertificateSaysSo()
    {
        using X509Certificate2 certificate = SelfSigned(-1, 1);
        PdfSignatureInspectionEntry entry = Checked(ReallySigned(certificate));
        entry = entry with { Verification = entry.Verification with { RevocationStatus = PdfCertificateRevocationStatus.Revoked } };

        Assert.Equal(PdfCertificateTrustStatus.Untrusted, entry.Verification.CertificateTrustStatus);
        Assert.Equal(["Str_Panel_SigRevoked"], SignatureStatus.Keys(entry));
    }

    [Fact]
    public void ATrustedCertificateIsValid()
    {
        using X509Certificate2 certificate = SelfSigned(-1, 1);

        Assert.Equal(["Str_Panel_SigValid"], SignatureStatus.Keys(Checked(ReallySigned(certificate), certificate)));
    }

    // "Intact" beside "changed after signing" reads as a contradiction, so a later change leaves it out.
    [Theory]
    [InlineData("untrusted", "Str_Panel_SigCertNotTrusted", "Certificate not trusted, changed after signing")]
    [InlineData("revoked", "Str_Panel_SigCertRevoked", "Certificate revoked, changed after signing")]
    [InlineData("early", "Str_Panel_SigCertNotYetValid", "Certificate not valid yet, changed after signing")]
    public void ALaterChangeLeavesOutIntact(string problem, string key, string english)
    {
        using X509Certificate2 certificate = problem == "early" ? SelfSigned(2, 4) : SelfSigned(-1, 1);
        var update = new PdfIncrementalUpdateBuilder(PdfDocument.Open(ReallySigned(certificate)));
        update.AddObject(new PdfInteger(1));
        PdfSignatureInspectionEntry entry = Checked(update.Build());
        if (problem == "revoked")
            entry = entry with { Verification = entry.Verification with { RevocationStatus = PdfCertificateRevocationStatus.Revoked } };

        Assert.Equal([key, "Str_Panel_SigChanged"], SignatureStatus.Keys(entry));
        Assert.Contains("Overall validation: " + english, new PdfSignatureInspectionReport([entry]).ToText());
    }

    [Fact]
    public void TheReportAndTheCommandLineUseTheSameWords()
    {
        using X509Certificate2 certificate = SelfSigned(-1, 1);
        var update = new PdfIncrementalUpdateBuilder(PdfDocument.Open(ReallySigned(certificate)));
        update.AddObject(new PdfInteger(1));
        var english = new Dictionary<string, string>
        {
            ["Str_Rep_Sig_Overall"] = "Overall validation: {0}",
            ["Str_Panel_SigCertNotTrusted"] = "Certificate not trusted",
            ["Str_Panel_SigChanged"] = "changed after signing",
        };
        var report = new PdfSignatureInspectionReport([Checked(update.Build())]);

        const string words = "Overall validation: Certificate not trusted, changed after signing";
        Assert.Contains(words, LocalizedReports.Signatures(report, key => english.GetValueOrDefault(key, key)));
        Assert.Contains(words, report.ToText());
    }

    private static X509Certificate2 SelfSigned(int fromDays, int toDays)
    {
        using RSA key = RSA.Create(2048);
        return new CertificateRequest("CN=KillerPDF Signature Status Test", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            .CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(fromDays), DateTimeOffset.UtcNow.AddDays(toDays));
    }

    private static byte[] ReallySigned(X509Certificate2 certificate) => PdfDetachedSignatureWriter.Sign(
        PdfDocument.Open(new PdfDocumentBuilder().AddBlankPage().Build()), content =>
        {
            var cms = new SignedCms(new ContentInfo(content.ToArray()), detached: true);
            cms.ComputeSignature(new CmsSigner(certificate) { IncludeOption = X509IncludeOption.EndCertOnly });
            return cms.Encode();
        }, new PdfSignatureOptions { ReservedSignatureSize = 8192 });

    // Checked as the panel does, without the certificates this computer trusts by hand.
    private static PdfSignatureInspectionEntry Checked(byte[] file, X509Certificate2? trusted = null) =>
        Assert.Single(PdfSignatureInspection.Inspect(PdfDocument.Open(file), new PdfSignatureTrustOptions
        {
            AdditionalTrustRoots = trusted is null ? [] : [trusted],
            RevocationMode = X509RevocationMode.Offline,
            UseTrustedSignatureTimestamp = true,
            DisableCertificateDownloads = true,
        }).Entries);

    private static PdfSignatureInspectionEntry Entry(PdfSignatureCertificationPermission permission, bool changeAfter)
    {
        byte[] source = new PdfDocumentBuilder().AddBlankPage().Build();
        byte[] signed = PdfDetachedSignatureWriter.Sign(
            PdfDocument.Open(source), _ => [0x30, 0x00], new PdfSignatureOptions
            {
                CertificationPermission = permission,
                ReservedSignatureSize = 8
            });
        if (changeAfter)
        {
            var update = new PdfIncrementalUpdateBuilder(PdfDocument.Open(signed));
            update.AddObject(new PdfInteger(1));
            signed = update.Build();
        }
        return Assert.Single(PdfSignatureInspection.Inspect(PdfDocument.Open(signed)).Entries);
    }
}
