using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using KillerPdf.Engine.Security;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPdf.Engine.Tests.Security;

public sealed class PdfCertificateRecipientEncryptionTests
{
    [Fact]
    public void EachAuthorizedRecipientRecoversTheSameFileKeyAndPermissions()
    {
        using X509Certificate2 first = Certificate("CN=First recipient");
        using X509Certificate2 second = Certificate("CN=Second recipient");

        PdfCertificateRecipientMaterial created =
            PdfCertificateRecipientEncryption.Create(
                [first, second], -44, encryptMetadata: false);
        PdfCertificateRecipientMaterial openedFirst =
            PdfCertificateRecipientEncryption.Open(
                created.RecipientBlocks, first, encryptMetadata: false);
        PdfCertificateRecipientMaterial openedSecond =
            PdfCertificateRecipientEncryption.Open(
                created.RecipientBlocks, second, encryptMetadata: false);

        Assert.Equal(32, created.FileKey.Length);
        Assert.Equal(2, created.RecipientBlocks.Count);
        Assert.Equal(created.FileKey.ToArray(), openedFirst.FileKey.ToArray());
        Assert.Equal(created.FileKey.ToArray(), openedSecond.FileKey.ToArray());
        Assert.NotEqual(created.FileKey.ToArray(),
            PdfCertificateRecipientEncryption.Open(
                created.RecipientBlocks, first).FileKey.ToArray());
        Assert.Equal(-44, openedFirst.PermissionFlags);
        Assert.Equal(-44, openedSecond.PermissionFlags);

        var envelope = new EnvelopedCms();
        envelope.Decode(created.RecipientBlocks[0].Span);
        envelope.Decrypt(new X509Certificate2Collection(first));
        Assert.Equal([0xFF, 0xFF, 0xFF, 0xD4], envelope.ContentInfo.Content[20..]);

        PdfCertificateRecipientMaterial aes128 = PdfCertificateRecipientEncryption.Open(
            created.RecipientBlocks, first, 16, encryptMetadata: false);
        Assert.Equal(16, aes128.FileKey.Length);
        Assert.Equal(-44, aes128.PermissionFlags);
    }

    [Fact]
    public void UnlistedRecipientCannotRecoverMaterial()
    {
        using X509Certificate2 allowed = Certificate("CN=Allowed recipient");
        using X509Certificate2 denied = Certificate("CN=Denied recipient");
        PdfCertificateRecipientMaterial material =
            PdfCertificateRecipientEncryption.Create([allowed], -4);

        Assert.Throws<CryptographicException>(() =>
            PdfCertificateRecipientEncryption.Open(material.RecipientBlocks, denied));
        Assert.Throws<ArgumentException>(() =>
            PdfCertificateRecipientEncryption.Create([], -4));
        Assert.Throws<ArgumentException>(() =>
            PdfCertificateRecipientEncryption.Create([allowed, allowed], -4));
    }

    [Fact]
    public void AuthoredCertificateEncryptedPdfOpensOnlyForARecipient()
    {
        using X509Certificate2 allowed = Certificate("CN=Allowed PDF recipient");
        using X509Certificate2 denied = Certificate("CN=Denied PDF recipient");
        byte[] bytes = new PdfDocumentBuilder()
            .SetCertificateEncryption(new PdfCertificateEncryptionOptions
            {
                Recipients = [allowed],
                AllowContentCopying = false
            })
            .AddPage(300, 400, new PdfContentStreamBuilder().BeginText()
                .SetFont(PdfStandardFont.Helvetica, 12).MoveText(20, 30)
                .ShowLatin1Text("certificate secret").EndText())
            .Build();

        PdfDocument opened = PdfDocument.Open(bytes, allowed);

        Assert.True(opened.IsEncrypted);
        Assert.True(opened.IsDecrypted);
        Assert.False(opened.DeclaredPermissions!.AllowContentCopying);
        Assert.Equal("certificate secret", new PdfPageContentReader(opened).Read(0).Text);
        Assert.Equal(-1, bytes.AsSpan().IndexOf("certificate secret"u8));
        Assert.Throws<CryptographicException>(() => PdfDocument.Open(bytes, denied));
    }

    [Fact]
    public void AKeyThatOnlyDecryptsOpensThePdfForItsCertificate()
    {
        // A smart card keeps its key: the certificate has none, and the key decrypts but never leaves.
        using X509Certificate2 holder = Certificate("CN=Card holder");
        using X509Certificate2 other = Certificate("CN=Someone else");
        using var certificate = X509CertificateLoader.LoadCertificate(holder.RawData);
        using var card = new DecryptOnlyRsa(holder.GetRSAPrivateKey()!);
        using var wrongCard = new DecryptOnlyRsa(other.GetRSAPrivateKey()!);
        byte[] bytes = new PdfDocumentBuilder()
            .SetCertificateEncryption(new PdfCertificateEncryptionOptions { Recipients = [holder] })
            .AddPage(300, 400, new PdfContentStreamBuilder().BeginText()
                .SetFont(PdfStandardFont.Helvetica, 12).MoveText(20, 30)
                .ShowLatin1Text("card secret").EndText())
            .Build();

        Assert.False(certificate.HasPrivateKey);
        PdfDocument opened = PdfDocument.OpenWithCompatibilityRecovery(bytes, certificate, () => card);

        Assert.True(opened.IsDecrypted);
        Assert.Equal("card secret", new PdfPageContentReader(opened).Read(0).Text);
        Assert.True(card.Decrypted);
        Assert.Throws<CryptographicException>(() => PdfDocument.OpenWithCompatibilityRecovery(bytes, certificate, () => wrongCard));
    }

    [Fact]
    public void ACardCertificateWhoseSerialStartsWithZeroStillFindsItsBlock()
    {
        // A serial whose first byte is 0 keeps it there in DER; the block's serial and the certificate's must still match.
        using RSA issuerKey = RSA.Create(2048);
        using X509Certificate2 issuer = new CertificateRequest("CN=Card issuer", issuerKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
        {
            CertificateExtensions = { new X509BasicConstraintsExtension(true, false, 0, true) }
        }.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-2), DateTimeOffset.UtcNow.AddDays(60));
        using RSA holderKey = RSA.Create(2048);
        using X509Certificate2 issued = new CertificateRequest("CN=Card holder", holderKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            .Create(issuer, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30), [0x00, 0x00, 0x8F, 0x12, 0x34]);
        using X509Certificate2 holder = issued.CopyWithPrivateKey(holderKey);
        using var certificate = X509CertificateLoader.LoadCertificate(holder.RawData);
        using var card = new DecryptOnlyRsa(holder.GetRSAPrivateKey()!);
        byte[] bytes = new PdfDocumentBuilder()
            .SetCertificateEncryption(new PdfCertificateEncryptionOptions { Recipients = [holder] })
            .AddPage(300, 400, new PdfContentStreamBuilder())
            .Build();

        Assert.StartsWith("00", certificate.SerialNumber, StringComparison.Ordinal);
        Assert.True(PdfDocument.OpenWithCompatibilityRecovery(bytes, certificate, () => card).IsDecrypted);
    }

    [Fact]
    public void ACardIsAskedForItsKeyOnlyWhenTheFileIsAddressedToItsCertificate()
    {
        // Asking a card for its key can ask for its PIN, so a card the file was not encrypted for is never asked.
        using X509Certificate2 holder = Certificate("CN=Card holder");
        using X509Certificate2 other = Certificate("CN=Someone else");
        using var otherCertificate = X509CertificateLoader.LoadCertificate(other.RawData);
        using var otherCard = new DecryptOnlyRsa(other.GetRSAPrivateKey()!);
        byte[] bytes = new PdfDocumentBuilder()
            .SetCertificateEncryption(new PdfCertificateEncryptionOptions { Recipients = [holder] })
            .AddPage(300, 400, new PdfContentStreamBuilder())
            .Build();
        bool asked = false;

        Assert.Throws<CryptographicException>(() => PdfDocument.OpenWithCompatibilityRecovery(bytes, otherCertificate, () => { asked = true; return otherCard; }));
        Assert.False(asked);
    }

    [Fact]
    public void AKeyThatOnlyDecryptsOpensThePdfWhenTheCertificateNameIsWrittenAsUtf8()
    {
        // OpenSSL and most card issuers write names as UTF8String, where .NET picks PrintableString.
        var name = new System.Formats.Asn1.AsnWriter(System.Formats.Asn1.AsnEncodingRules.DER);
        using (name.PushSequence())
        using (name.PushSetOf())
        using (name.PushSequence())
        {
            name.WriteObjectIdentifier("2.5.4.3");
            name.WriteCharacterString(System.Formats.Asn1.UniversalTagNumber.UTF8String, "Card holder");
        }
        using RSA key = RSA.Create(2048);
        using X509Certificate2 holder = new CertificateRequest(new X500DistinguishedName(name.Encode()), key,
            HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            .CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        using var certificate = X509CertificateLoader.LoadCertificate(holder.RawData);
        using var card = new DecryptOnlyRsa(holder.GetRSAPrivateKey()!);
        byte[] bytes = new PdfDocumentBuilder()
            .SetCertificateEncryption(new PdfCertificateEncryptionOptions { Recipients = [holder] })
            .AddPage(300, 400, new PdfContentStreamBuilder().BeginText()
                .SetFont(PdfStandardFont.Helvetica, 12).MoveText(20, 30)
                .ShowLatin1Text("utf8 card").EndText())
            .Build();

        PdfDocument opened = PdfDocument.OpenWithCompatibilityRecovery(bytes, certificate, () => card);

        Assert.Equal("utf8 card", new PdfPageContentReader(opened).Read(0).Text);
    }

    /// <summary>An RSA key that decrypts with PKCS #1 and refuses to give up its private parts, as a card's does.</summary>
    private sealed class DecryptOnlyRsa(RSA inner) : RSA
    {
        internal bool Decrypted { get; private set; }
        public override int KeySize { get => inner.KeySize; set => throw new NotSupportedException(); }
        public override KeySizes[] LegalKeySizes => inner.LegalKeySizes;
        public override RSAParameters ExportParameters(bool includePrivateParameters) =>
            includePrivateParameters ? throw new CryptographicException("The key stays on the card.") : inner.ExportParameters(false);
        public override void ImportParameters(RSAParameters parameters) => throw new NotSupportedException();
        public override byte[] Decrypt(byte[] data, RSAEncryptionPadding padding)
        {
            Decrypted = true;
            return inner.Decrypt(data, padding);
        }
        protected override void Dispose(bool disposing) { if (disposing) inner.Dispose(); base.Dispose(disposing); }
    }

    private static X509Certificate2 Certificate(string subject)
    {
        using RSA key = RSA.Create(2048);
        var request = new CertificateRequest(subject, key,
            HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddDays(30));
    }
}
