using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;

namespace KillerPdf.Engine.Signing;

/// <summary>Combined structural, cryptographic, trust, and revision details for one signature.</summary>
public sealed record PdfSignatureInspectionEntry(
    PdfSignatureInfo Signature,
    PdfSignatureVerificationResult Verification,
    PdfSignedRevisionAnalysis? Revision,
    PdfPadesProfile PadesProfile)
{
    /// <summary>Gets what to tell a reader about this signature. It is
    /// <see cref="PdfSignatureVerdict.Invalid"/> only when the signature doesn't match the document or can't
    /// be read; what is wrong with the certificate of an intact signature has verdicts of its own.</summary>
    public PdfSignatureVerdict Verdict
    {
        get
        {
            if (!Signature.IsSigned) return PdfSignatureVerdict.Unsigned;
            // Any later revision breaks these two, however intact the signed bytes still are.
            if (Revision?.PermissionAssessment == PdfSignedRevisionPermissionAssessment.Prohibited)
                return PdfSignatureVerdict.CertificationBroken;
            if (Signature.FieldLockPermission == PdfSignatureLockPermission.NoChanges && Revision?.HasLaterChanges == true)
                return PdfSignatureVerdict.LockBroken;
            if (!Verification.IsStructurallyValid || !Verification.IsCryptographicallyValid) return PdfSignatureVerdict.Invalid;
            // A revoked certificate, and a self-signed one that isn't valid yet, count as untrusted too, so
            // the more exact reason goes first.
            if (Verification.RevocationStatus == PdfCertificateRevocationStatus.Revoked) return PdfSignatureVerdict.CertificateRevoked;
            if (Verification.CertificateTimeStatus == PdfCertificateTimeStatus.NotYetValid) return PdfSignatureVerdict.CertificateNotYetValid;
            if (Verification.CertificateTrustStatus == PdfCertificateTrustStatus.Untrusted) return PdfSignatureVerdict.CertificateNotTrusted;
            return Verification.ValidationStatus == PdfSignatureValidationStatus.Valid
                ? PdfSignatureVerdict.Valid : PdfSignatureVerdict.NotFullyVerified;
        }
    }
}

/// <summary>What to tell a reader about one signature.</summary>
public enum PdfSignatureVerdict
{
    /// <summary>The field is waiting to be signed.</summary>
    Unsigned,
    /// <summary>The signature doesn't match the document, or can't be read.</summary>
    Invalid,
    /// <summary>The document changed after a certification that allows no changes.</summary>
    CertificationBroken,
    /// <summary>The document changed after a signature that locked it.</summary>
    LockBroken,
    /// <summary>The signature is intact, but its certificate was revoked.</summary>
    CertificateRevoked,
    /// <summary>The signature is intact, but its certificate is not valid yet.</summary>
    CertificateNotYetValid,
    /// <summary>The signature is intact, but nobody this computer trusts vouches for its certificate.</summary>
    CertificateNotTrusted,
    /// <summary>The signature is intact, and something about its certificate could not be checked.</summary>
    NotFullyVerified,
    /// <summary>The signature is intact and its certificate passed every check.</summary>
    Valid
}

/// <summary>A reusable report for every signature in a document.</summary>
public sealed partial record PdfSignatureInspectionReport(IReadOnlyList<PdfSignatureInspectionEntry> Entries)
{
    private static readonly PdfSignatureInspectionJsonContext CompactJson = new(JsonOptions(false));
    private static readonly PdfSignatureInspectionJsonContext IndentedJson = new(JsonOptions(true));

    /// <summary>Formats signature integrity, trust, evidence, and revision details for review.</summary>
    public string ToText()
    {
        var output = new StringBuilder()
            .Append("Signatures: ").AppendLine(Entries.Count.ToString());
        foreach (PdfSignatureInspectionEntry entry in Entries)
        {
            // An empty signature field has nothing to verify; it is only waiting to be signed.
            if (!entry.Signature.IsSigned)
            {
                output.AppendLine(entry.Signature.FieldName).AppendLine("  Signed: No");
                continue;
            }
            output.AppendLine(entry.Signature.FieldName)
                .Append("  Signed: ").AppendLine(entry.Signature.IsSigned ? "Yes" : "No")
                .Append("  Document timestamp: ")
                .AppendLine(entry.Signature.IsDocumentTimestamp ? "Yes" : "No")
                .Append("  Cryptographic integrity: ")
                .AppendLine(entry.Verification.IsCryptographicallyValid ? "Valid" : "Invalid")
                .Append("  Overall validation: ")
                .AppendLine(Words(entry))
                .Append("  Certificate trust: ")
                .AppendLine(entry.Verification.CertificateTrustStatus.ToString())
                .Append("  Revocation: ")
                .AppendLine(entry.Verification.RevocationStatus.ToString())
                .Append("  PAdES evidence: ").AppendLine(entry.PadesProfile.ToString())
                .Append("  Covers whole document: ")
                .AppendLine(entry.Signature.CoversWholeDocument ? "Yes" : "No");
            Add("  Signer name: ", entry.Signature.SignerName);
            if (entry.Signature.SigningTime is DateTimeOffset signingTime)
                output.Append("  Signing time: ").AppendLine(signingTime.ToString("O"));
            Add("  Reason: ", entry.Signature.Reason);
            Add("  Location: ", entry.Signature.Location);
            Add("  Contact: ", entry.Signature.ContactInformation);
            if (entry.Verification.RequestedRevocationMode is { } revocationMode)
                output.Append("  Requested revocation mode: ")
                    .AppendLine(revocationMode.ToString());
            if (entry.Verification.RequestedVerificationTime is DateTime verificationTime)
                output.Append("  Requested verification time: ")
                    .AppendLine(verificationTime.ToString("O"));
            if (entry.Verification.EvaluatedVerificationTime is DateTime evaluatedTime)
                output.Append("  Evaluated verification time: ").AppendLine(evaluatedTime.ToString("O"));
            if (entry.Verification.SignatureTimestampStatus != PdfSignatureTimestampStatus.NotChecked)
            {
                output.Append("  Signature timestamp: ").AppendLine(entry.Verification.SignatureTimestampStatus.ToString());
                output.Append("  Timestamp authority revocation: ").AppendLine(entry.Verification.TimestampRevocationStatus.ToString());
            }
            if (entry.Verification.TrustedTimestampTime is DateTimeOffset timestampTime)
                output.Append("  Trusted signature timestamp: ").AppendLine(timestampTime.ToString("O"));
            Add("  Timestamp evidence: ", entry.Verification.TimestampError);
            Add("  Timestamp authority subject: ", entry.Verification.TimestampAuthoritySubject);
            Add("  Timestamp authority certificate SHA-256: ", entry.Verification.TimestampAuthorityCertificateSha256);
            if (entry.Verification.CertificateDownloadsDisabled is bool downloadsDisabled)
                output.Append("  Network certificate retrieval: ")
                    .AppendLine(downloadsDisabled ? "Disabled" : "Allowed");
            Add("  Signer subject: ", entry.Verification.SignerSubject);
            Add("  Signer issuer: ", entry.Verification.SignerIssuer);
            Add("  Certificate SHA-256: ", entry.Verification.SignerCertificateSha256);
            Add("  Digest algorithm: ", entry.Verification.DigestAlgorithmOid);
            Add("  Signature algorithm: ", entry.Verification.SignatureAlgorithmOid);
            foreach (string policy in entry.Verification.SignaturePolicyOids)
                output.Append("  Signature policy: ").AppendLine(policy);
            if (entry.Verification.CertificateNotBefore is DateTimeOffset notBefore)
                output.Append("  Certificate valid from: ")
                    .AppendLine(notBefore.ToString("O"));
            if (entry.Verification.CertificateNotAfter is DateTimeOffset notAfter)
                output.Append("  Certificate valid until: ")
                    .AppendLine(notAfter.ToString("O"));
            if (entry.Verification.IsCertificateTimeValid is bool timeValid)
            {
                string certificateTimeLabel = entry.Verification.CertificateTimeStatus == PdfCertificateTimeStatus.NotChecked
                    ? timeValid ? "Valid" : "Invalid" : entry.Verification.CertificateTimeStatus.ToString();
                output.Append("  Certificate time validity: ")
                    .AppendLine(certificateTimeLabel);
            }
            foreach (string error in entry.Verification.CertificateChainErrors)
                output.Append("  Certificate chain: ").AppendLine(error);
            foreach ((PdfCertificateChainElement certificate, int index) in
                entry.Verification.CertificateChain.Select((certificate, index) =>
                    (certificate, index)))
            {
                output.Append("  Chain certificate ").Append(index + 1).Append(": ")
                    .AppendLine(certificate.Subject)
                    .Append("    Issuer: ").AppendLine(certificate.Issuer)
                    .Append("    SHA-256: ").AppendLine(certificate.Sha256Fingerprint);
                foreach (string status in certificate.StatusMessages)
                    output.Append("    Status: ").AppendLine(status);
            }
            if (entry.Revision is not null)
                output.Append("  Later changes: ")
                    .AppendLine(entry.Revision.HasLaterChanges ? "Yes" : "No");
            if (!string.IsNullOrWhiteSpace(entry.Verification.Error))
                output.Append("  Verification error: ")
                    .AppendLine(entry.Verification.Error);
        }
        return output.ToString();

        void Add(string label, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
                output.Append(label).AppendLine(value);
        }
    }

    // The English words of KillerPDF's signatures panel.
    private static string Words(PdfSignatureInspectionEntry entry)
    {
        // "Intact" beside "changed after signing" would read as a contradiction.
        bool changed = entry.Revision?.HasLaterChanges == true;
        string words = entry.Verdict switch
        {
            PdfSignatureVerdict.CertificateRevoked when changed => "Certificate revoked",
            PdfSignatureVerdict.CertificateNotYetValid when changed => "Certificate not valid yet",
            PdfSignatureVerdict.CertificateNotTrusted when changed => "Certificate not trusted",
            PdfSignatureVerdict.Unsigned => "Not signed",
            PdfSignatureVerdict.CertificationBroken => "Certification broken, changed after certifying",
            PdfSignatureVerdict.LockBroken => "Lock broken, changed after signing",
            PdfSignatureVerdict.Invalid => "Invalid",
            PdfSignatureVerdict.CertificateRevoked => "Intact, certificate revoked",
            PdfSignatureVerdict.CertificateNotYetValid => "Intact, certificate not valid yet",
            PdfSignatureVerdict.CertificateNotTrusted => "Intact, certificate not trusted",
            PdfSignatureVerdict.Valid => "Valid",
            _ => "Not fully verified"
        };
        return changed && entry.Verdict is not (PdfSignatureVerdict.CertificationBroken or PdfSignatureVerdict.LockBroken)
                ? words + ", changed after signing" : words;
    }

    /// <summary>Exports inspection details without embedding CMS or signed document bytes.</summary>
    public string ToJson(bool indented = false)
    {
        return JsonSerializer.Serialize(new ReportFile(1,
            [.. Entries.Select(entry => new ReportSignature(
                entry.Signature.FieldName,
                entry.Signature.IsSigned,
                entry.Signature.IsCertificationSignature,
                entry.Signature.IsDocumentTimestamp,
                entry.Signature.CertificationPermission,
                entry.Signature.FieldLockAction,
                entry.Signature.FieldLockPermission,
                entry.Signature.LockedFields,
                entry.Signature.SignerName,
                entry.Signature.Reason,
                entry.Signature.Location,
                entry.Signature.ContactInformation,
                entry.Signature.SigningTime,
                entry.Signature.ByteRange,
                entry.Signature.HasValidByteRange,
                entry.Signature.CoversWholeDocument,
                entry.PadesProfile,
                entry.Verification,
                entry.Revision))]),
            indented ? IndentedJson.ReportFile : CompactJson.ReportFile);
    }

    private sealed record ReportFile(int Version, ReportSignature[] Signatures);

    private sealed record ReportSignature(
        string FieldName,
        bool IsSigned,
        bool IsCertificationSignature,
        bool IsDocumentTimestamp,
        PdfSignatureCertificationPermission? CertificationPermission,
        PdfSignatureLockAction? FieldLockAction,
        PdfSignatureLockPermission? FieldLockPermission,
        IReadOnlyList<string>? LockedFields,
        string? SignerName,
        string? Reason,
        string? Location,
        string? ContactInformation,
        DateTimeOffset? SigningTime,
        IReadOnlyList<long>? ByteRange,
        bool HasValidByteRange,
        bool CoversWholeDocument,
        PdfPadesProfile PadesProfile,
        PdfSignatureVerificationResult Verification,
        PdfSignedRevisionAnalysis? Revision);

    private static JsonSerializerOptions JsonOptions(bool indented) => new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = indented
    };

    [JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
    [JsonSerializable(typeof(ReportFile))]
    private sealed partial class PdfSignatureInspectionJsonContext : JsonSerializerContext;
}

/// <summary>Inspects all document signatures through one reusable API.</summary>
public static class PdfSignatureInspection
{
    /// <summary>Checks integrity and revision coverage without evaluating certificate trust.</summary>
    public static PdfSignatureInspectionReport Inspect(PdfDocument document) =>
        Inspect(document, null);

    /// <summary>Checks integrity, configured certificate trust, and revision coverage.</summary>
    public static PdfSignatureInspectionReport Inspect(
        PdfDocument document, PdfSignatureTrustOptions? trustOptions)
    {
        ArgumentNullException.ThrowIfNull(document);
        PdfSignatureInspectionEntry[] entries = [.. PdfSignatureReader.Read(document)
            .Select(signature => InspectOne(document, signature, trustOptions))];
        return new PdfSignatureInspectionReport(Array.AsReadOnly(entries));
    }

    // One unreadable signature must not hide the others, so each entry fails on its own.
    private static PdfSignatureInspectionEntry InspectOne(
        PdfDocument document, PdfSignatureInfo signature, PdfSignatureTrustOptions? trustOptions)
    {
        try
        {
            return new PdfSignatureInspectionEntry(
                signature,
                trustOptions is null
                    ? PdfSignatureVerifier.VerifyIntegrity(document, signature)
                    : PdfSignatureVerifier.VerifyTrust(document, signature, trustOptions),
                signature.HasValidByteRange
                    ? PdfSignedRevisionAnalyzer.Analyze(document, signature)
                    : null,
                PdfPadesProfileInspector.Inspect(document, signature));
        }
        catch (Exception exception) when (exception is FormatException or InvalidOperationException
            or NotSupportedException or System.Security.Cryptography.CryptographicException
            or System.Formats.Asn1.AsnContentException or ArgumentException)
        {
            return new PdfSignatureInspectionEntry(signature, new PdfSignatureVerificationResult
            {
                IsStructurallyValid = false,
                CertificateTrustWasChecked = trustOptions is not null,
                Error = "The signature could not be inspected: " + exception.Message
            }, null, PdfPadesProfile.None);
        }
    }
}
