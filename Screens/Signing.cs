using System.Formats.Asn1;
using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using KillerPdf.Engine.Signing;
using KillerPDF.Services;
using KillerPDF.Services.Signing;

namespace KillerPDF.Screens
{
    /// <summary>A certificate to sign with, the certificates that issued it, and its private key. The key
    /// may live in the system's own store and sign there, so it is never read out.</summary>
    internal sealed record SigningKey(X509Certificate2 Certificate, IReadOnlyList<X509Certificate2> Chain, AsymmetricAlgorithm Key)
    {
        /// <summary>The name the certificate gives its holder.</summary>
        internal string Name => Certificate.GetNameInfo(X509NameType.SimpleName, forIssuer: false) is { Length: > 0 } name ? name : Certificate.Subject;

        /// <summary>A certificate file, opened with its password. Throws when the password is wrong or the
        /// file holds no key that can sign.</summary>
        internal static SigningKey FromFile(byte[] pfx, string password)
        {
            var all = X509CertificateLoader.LoadPkcs12Collection(pfx, password, X509KeyStorageFlags.Exportable);
            var holder = all.FirstOrDefault(c => c.HasPrivateKey) ?? throw new CryptographicException("The file has no private key.");
            AsymmetricAlgorithm key = (AsymmetricAlgorithm?)holder.GetRSAPrivateKey() ?? holder.GetECDsaPrivateKey()
                ?? throw new CryptographicException("The key is neither RSA nor ECDSA.");
            return new(holder, [.. all.Where(c => !ReferenceEquals(c, holder))], key);
        }
    }

    /// <summary>What a signature says besides who made it, and where it shows, if it shows.</summary>
    internal sealed record SignDetails(string? Reason, string? Location, string? Contact, SignPlace? Place,
        SigningKind Kind = SigningKind.Regular, bool Locks = false);

    /// <summary>A signature that shows on a page: the page, the part of it as it is shown, and what it looks like.</summary>
    internal sealed record SignPlace(int Page, SignaturePart Part, VisibleLook Look);

    /// <summary>Signs the open document, as the Windows app does: a detached CMS over the file with the
    /// certificate bound to it, in a field the document prepared or a new one.</summary>
    internal static class Signing
    {
        private static readonly Oid Sha256 = new("2.16.840.1.101.3.4.2.1");

        /// <summary>How the signature is drawn into the file, or null for one that doesn't show. The screen's own
        /// thread has to do it, since the system writes some scripts.</summary>
        internal static PdfSignatureAppearance? Appearance(PdfFile file, SignPlace? place)
        {
            if (place is null) return null;
            var page = file.Info[place.Page];
            var (left, bottom, width, height) = SignatureFace.OnPage(page, place.Part);
            return new PdfSignatureAppearance
            {
                Left = left, Bottom = bottom, Width = width, Height = height, Text = place.Look.Text, Form = SignatureFace.Form(page, place.Part, place.Look),
            };
        }

        /// <summary>The file with the signature added to its end. What was signed before stays signed.</summary>
        /// <param name="appearance">What <see cref="Appearance"/> drew for the place in the details.</param>
        internal static byte[] Sign(PdfFile file, SigningKey key, SignDetails details, DateTimeOffset when, PdfSignatureAppearance? appearance)
        {
            var document = file.Document;
            string newField = PdfDetachedSignatureWriter.FindAvailableSignatureFieldName(document, preferNewField: true);
            // A certification leaves the document's empty field for the next signer, who can't get another one.
            string field = details.Place is null && details.Kind == SigningKind.Regular ? PdfDetachedSignatureWriter.FindAvailableSignatureFieldName(document) : newField;
            var options = new PdfSignatureOptions
            {
                FieldName = field,
                SignerName = key.Name,
                SigningTime = when,
                Reason = Blank(details.Reason),
                Location = Blank(details.Location),
                ContactInformation = Blank(details.Contact),
                SignerCertificate = key.Certificate.RawDataMemory,
                CertificateChain = [.. key.Chain.Select(c => (ReadOnlyMemory<byte>)c.RawData)],
                CertificationPermission = SigningChoices.Level(details.Kind),
                LockDocument = details.Locks && details.Kind == SigningKind.Regular,
                PageIndex = details.Place?.Page ?? 0,
                VisibleAppearance = appearance,
            };
            return SignWithFallback(document, data => Cms(key, data), options, newField);
        }

        // A field the document prepared can ask for what this signature cannot give. An uncertified document
        // is then signed in a new field. The signer is asked to sign once only.
        private static byte[] SignWithFallback(KillerPdf.Engine.Documents.PdfDocument document, Func<ReadOnlyMemory<byte>, byte[]> cms, PdfSignatureOptions options, string newField)
        {
            bool signed = false;
            try
            {
                return PdfDetachedSignatureWriter.Sign(document, data => { signed = true; return cms(data); }, options);
            }
            catch (InvalidOperationException refused) when (options.FieldName != newField && !signed)
            {
                try { return PdfDetachedSignatureWriter.Sign(document, cms, options with { FieldName = newField }); }
                catch (InvalidOperationException)
                {
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(refused);
                    throw;
                }
            }
        }

        private static byte[] Cms(SigningKey key, ReadOnlyMemory<byte> data)
        {
            if (data.IsEmpty) throw new CryptographicException("The content to sign was empty.");
            var cms = new SignedCms(new ContentInfo(data.ToArray()), detached: true);
            var signer = new CmsSigner(SubjectIdentifierType.IssuerAndSerialNumber, key.Certificate, key.Key)
            {
                DigestAlgorithm = Sha256,
                IncludeOption = X509IncludeOption.EndCertOnly,
            };
            signer.Certificates.AddRange(key.Chain.ToArray());
            // ESSCertIDv2 (RFC 5035) binds the certificate to the signature, as the Windows app does.
            var binding = new AsnWriter(AsnEncodingRules.DER);
            binding.PushSequence();
            binding.PushSequence();
            binding.PushSequence();
            binding.WriteOctetString(SHA256.HashData(key.Certificate.RawData));
            binding.PopSequence();
            binding.PopSequence();
            binding.PopSequence();
            signer.SignedAttributes.Add(new AsnEncodedData(new Oid("1.2.840.113549.1.9.16.2.47"), binding.Encode()));
            cms.ComputeSignature(signer, silent: true);
            return cms.Encode();
        }

        /// <summary>The words that show in a visible signature, as the Windows app writes them, without the
        /// lines that would be empty.</summary>
        internal static string Shown(string template, string name, DateTimeOffset when, string? reason, string? location)
        {
            var lines = template.Replace("\r", "").Split('\n')
                .Where(l => !(l.Contains("{reason}") && Blank(reason) == null) && !(l.Contains("{location}") && Blank(location) == null))
                .Select(l => l.Replace("{name}", name).Replace("{date}", when.ToLocalTime().ToString("g", CultureInfo.CurrentCulture))
                    .Replace("{reason}", reason?.Trim()).Replace("{location}", location?.Trim()));
            return string.Join("\n", lines);
        }

        /// <summary>The signatures and empty signature fields in the file, each with its state in words keys,
        /// as the Windows app's panel shows them. Trust comes from the system's own roots; nothing is fetched.</summary>
        internal static IReadOnlyList<(PdfSignatureInfo Signature, string[] Keys)> Read(PdfFile file)
        {
            try
            {
                var report = PdfSignatureInspection.Inspect(file.Document, new PdfSignatureTrustOptions
                {
                    RevocationMode = X509RevocationMode.Offline,
                    UseTrustedSignatureTimestamp = true,
                    DisableCertificateDownloads = true,
                });
                return [.. report.Entries.Select(e => (e.Signature, SignatureStatus.Keys(e).Select(key => key["Str_".Length..]).ToArray()))];
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { return []; }
        }

        private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }
}
