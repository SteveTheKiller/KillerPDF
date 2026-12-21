using System;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Security;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

public sealed class ProtectDocumentIntegrationTests
{
    [Fact]
    public void ProtectWithPasswords_WritesARestrictedCopyAndLeavesTheSourceUnchanged()
    {
        string source = TempPdf("protect-source");
        string output = TempPdf("protect-output");
        try
        {
            File.WriteAllBytes(source, Source("password copy"));
            byte[] before = File.ReadAllBytes(source);

            PdfEngineIntegration.ProtectWithPasswords(source, output, new PdfPasswordEncryptionOptions
            {
                UserPassword = "open",
                OwnerPassword = "owner",
                AllowContentCopying = false
            }, allowSignatureInvalidation: false);

            Assert.Equal(before, File.ReadAllBytes(source));
            byte[] protectedCopy = File.ReadAllBytes(output);
            Assert.ThrowsAny<CryptographicException>(() => PdfDocument.Open(protectedCopy, "wrong"));
            PdfDocument opened = PdfDocument.Open(protectedCopy, "open");
            Assert.False(opened.DeclaredPermissions!.AllowContentCopying);
            Assert.Equal("password copy", new PdfPageContentReader(opened).Read(0).Text);
            Assert.False(PdfEngineIntegration.IsCertificateEncrypted(output));
        }
        finally
        {
            File.Delete(source);
            File.Delete(output);
        }
    }

    [Fact]
    public void ProtectForRecipients_OpensOnlyWithARecipientsPrivateKey()
    {
        string source = TempPdf("recipient-source");
        string output = TempPdf("recipient-output");
        string opened = TempPdf("recipient-opened");
        using X509Certificate2 allowed = Certificate("CN=KillerPDF allowed recipient");
        using X509Certificate2 denied = Certificate("CN=KillerPDF denied recipient");
        try
        {
            File.WriteAllBytes(source, Source("recipient copy"));
            Assert.False(PdfEngineIntegration.IsCertificateEncrypted(source));

            PdfEngineIntegration.ProtectForRecipients(source, output,
                new PdfCertificateEncryptionOptions { Recipients = [allowed] },
                allowSignatureInvalidation: false);

            Assert.True(PdfEngineIntegration.IsCertificateEncrypted(output));
            Assert.False(PdfEngineIntegration.TryRemoveCertificateEncryption(output, opened, [denied], out _));
            Assert.False(File.Exists(opened) && new FileInfo(opened).Length > 0);
            Assert.True(PdfEngineIntegration.TryRemoveCertificateEncryption(output, opened, [denied, allowed], out OpenedProtection access));
            Assert.True(access.Access.MayModify);
            PdfDocument decrypted = PdfDocument.Open(File.ReadAllBytes(opened));
            Assert.False(decrypted.IsEncrypted);
            Assert.Equal("recipient copy", new PdfPageContentReader(decrypted).Read(0).Text);
        }
        finally
        {
            File.Delete(source);
            File.Delete(output);
            File.Delete(opened);
        }
    }

    // Each recipient carries the permissions its author sealed for it. The copy KillerPDF reads from
    // is decrypted either way; a recipient that may not edit makes the app open it read-only.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARecipientsSealedPermissionsDecideWhetherItOpensEditable(bool allowModification)
    {
        string source = TempPdf("recipient-perm-source");
        string output = TempPdf("recipient-perm-output");
        string opened = TempPdf("recipient-perm-opened");
        using X509Certificate2 recipient = Certificate("CN=KillerPDF restricted recipient");
        try
        {
            File.WriteAllBytes(source, Source("restricted recipient copy"));
            PdfEngineIntegration.ProtectForRecipients(source, output,
                new PdfCertificateEncryptionOptions { Recipients = [recipient], AllowDocumentModification = allowModification },
                allowSignatureInvalidation: false);

            Assert.True(PdfEngineIntegration.TryRemoveCertificateEncryption(output, opened, [recipient], out OpenedProtection access));

            Assert.Equal(allowModification, access.Access.MayModify);
            Assert.Equal("restricted recipient copy",
                new PdfPageContentReader(PdfDocument.Open(File.ReadAllBytes(opened))).Read(0).Text);
        }
        finally
        {
            File.Delete(source);
            File.Delete(output);
            File.Delete(opened);
        }
    }

    [Fact]
    public void RecipientCertificatesNeedAnRsaKeyThatMayEncryptKeys()
    {
        using X509Certificate2 open = Certificate("CN=No key usage");
        using X509Certificate2 signingOnly = Certificate("CN=Signing only", X509KeyUsageFlags.DigitalSignature);
        using X509Certificate2 encipherment = Certificate("CN=Key encipherment", X509KeyUsageFlags.KeyEncipherment);
        using ECDsa curve = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using X509Certificate2 elliptic = new CertificateRequest("CN=Elliptic", curve, HashAlgorithmName.SHA256)
            .CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));

        Assert.True(PdfEngineIntegration.CanEncryptForRecipient(open));
        Assert.True(PdfEngineIntegration.CanEncryptForRecipient(encipherment));
        Assert.False(PdfEngineIntegration.CanEncryptForRecipient(signingOnly));
        Assert.False(PdfEngineIntegration.CanEncryptForRecipient(elliptic));
    }

    [Fact]
    public void ProtectDocumentIsReachableFromTheKeyboardAndTheSaveMenu()
    {
        string root = RepoRoot();
        string keyboard = File.ReadAllText(Path.Combine(root, "Shell", "KeyboardShortcuts.cs"));
        string files = File.ReadAllText(Path.Combine(root, "Shell", "FileOperations.cs"));

        Assert.Contains("if (!e.IsRepeat) OpenProtectDialog();", keyboard, StringComparison.Ordinal);
        // The Save menu's Protect tile (the menu is a tile strip now).
        Assert.Contains("Tile(Short(\"Str_Menu_ProtectDocument\"), \"CtrlShift:P\", OpenProtectDialog,", files, StringComparison.Ordinal);
    }

    [Fact]
    public void ACertificateWhoseKeyStaysOnACardOpensThroughTheKeyItIsGiven()
    {
        // On Linux a smart card's certificate comes without its key; NSS decrypts with it in place (Platform/CertificateStore.cs).
        string source = TempPdf("card-source");
        string output = TempPdf("card-output");
        string opened = TempPdf("card-opened");
        using X509Certificate2 holder = Certificate("CN=KillerPDF card holder");
        using X509Certificate2 card = X509CertificateLoader.LoadCertificate(holder.RawData);
        using RSA cardKey = holder.GetRSAPrivateKey()!;
        try
        {
            File.WriteAllBytes(source, Source("card copy"));
            PdfEngineIntegration.ProtectForRecipients(source, output,
                new PdfCertificateEncryptionOptions { Recipients = [holder] }, allowSignatureInvalidation: false);

            Assert.False(PdfEngineIntegration.TryRemoveCertificateEncryption(output, opened, [card], out _));
            Assert.True(PdfEngineIntegration.TryRemoveCertificateEncryption(output, opened, [card], out _,
                certificate => certificate.Thumbprint == holder.Thumbprint ? cardKey : null));
            Assert.Equal("card copy", new PdfPageContentReader(PdfDocument.Open(File.ReadAllBytes(opened))).Read(0).Text);
        }
        finally
        {
            File.Delete(source);
            File.Delete(output);
            File.Delete(opened);
        }
    }

    [Fact]
    public void OnlyTheCardTheFileIsForIsAskedForItsKeyAndTheKeyIsLetGo()
    {
        // Asking a card for its key can ask for its PIN, and a key it gives holds a handle on the card until it is disposed.
        string source = TempPdf("cards-source");
        string output = TempPdf("cards-output");
        string opened = TempPdf("cards-opened");
        using X509Certificate2 holder = Certificate("CN=KillerPDF card holder");
        using X509Certificate2 stranger = Certificate("CN=KillerPDF other card");
        using X509Certificate2 card = X509CertificateLoader.LoadCertificate(holder.RawData);
        using X509Certificate2 otherCard = X509CertificateLoader.LoadCertificate(stranger.RawData);
        var asked = new System.Collections.Generic.List<string>();
        var given = new System.Collections.Generic.List<CardKey>();
        try
        {
            File.WriteAllBytes(source, Source("cards copy"));
            PdfEngineIntegration.ProtectForRecipients(source, output,
                new PdfCertificateEncryptionOptions { Recipients = [holder] }, allowSignatureInvalidation: false);

            Assert.True(PdfEngineIntegration.TryRemoveCertificateEncryption(output, opened, [otherCard, card], out _, certificate =>
            {
                asked.Add(certificate.Subject);
                var key = new CardKey((certificate.Thumbprint == holder.Thumbprint ? holder : stranger).GetRSAPrivateKey()!);
                given.Add(key);
                return key;
            }));
            Assert.Equal([card.Subject], asked);
            Assert.All(given, key => Assert.True(key.LetGo));
        }
        finally
        {
            File.Delete(source);
            File.Delete(output);
            File.Delete(opened);
        }
    }

    private sealed class CardKey(RSA inner) : RSA
    {
        internal bool LetGo { get; private set; }
        public override int KeySize { get => inner.KeySize; set => throw new NotSupportedException(); }
        public override KeySizes[] LegalKeySizes => inner.LegalKeySizes;
        public override RSAParameters ExportParameters(bool includePrivateParameters) =>
            includePrivateParameters ? throw new CryptographicException("The key stays on the card.") : inner.ExportParameters(false);
        public override void ImportParameters(RSAParameters parameters) => throw new NotSupportedException();
        public override byte[] Decrypt(byte[] data, RSAEncryptionPadding padding) => inner.Decrypt(data, padding);
        protected override void Dispose(bool disposing) { if (disposing) { LetGo = true; inner.Dispose(); } base.Dispose(disposing); }
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Strings", "en-US.xaml")))
            dir = dir.Parent;
        Assert.True(dir != null, "could not locate the repo root from the test output folder");
        return dir!.FullName;
    }

    private static string TempPdf(string name) =>
        Path.Combine(Path.GetTempPath(), $"killerpdf-{name}-{Guid.NewGuid():N}.pdf");

    private static byte[] Source(string text) =>
        new PdfDocumentBuilder().AddPage(300, 400, new PdfContentStreamBuilder().BeginText()
            .SetFont(PdfStandardFont.Helvetica, 12).MoveText(20, 30).ShowLatin1Text(text).EndText()).Build();

    private static X509Certificate2 Certificate(string subject, X509KeyUsageFlags? usage = null)
    {
        using RSA key = RSA.Create(2048);
        var request = new CertificateRequest(subject, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        if (usage is { } flags) request.CertificateExtensions.Add(new X509KeyUsageExtension(flags, critical: true));
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
    }
}
