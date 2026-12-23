using System;
using System.Collections.Generic;
using System.Linq;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Signing;

namespace KillerPDF.Services.Signing
{
    /// <summary>A signature that approves a document, or one that certifies it and says what may still change.</summary>
    public enum SigningKind { Regular, CertifyNoChanges, CertifyForms, CertifyComments }

    /// <summary>Where a signature field is, in its page's own space.</summary>
    internal sealed record SigningField(int PageIndex, double Left, double Bottom, double Width, double Height);

    /// <summary>The signatures a document can still take. Certifying has to be the first signature, a certified
    /// document takes another one only in an empty field it already has, and one that was certified without
    /// changes or locked takes none. The words are string keys without their "Str_".</summary>
    internal sealed record SigningChoices(bool CanSign, bool CanCertify, bool HasEmptyField, string? Limit)
    {
        /// <summary>The empty field a certified document takes its next signature in, or null when the signer may
        /// choose the place.</summary>
        internal SigningField? Field { get; init; }

        private static SigningField? FindField(PdfDocument document, string name)
        {
            for (int page = 0; page < PdfPageInformation.Read(document).Count; page++)
                foreach (var widget in PdfFormWidgetReader.ReadPage(document, page))
                    if (widget.FieldKind == PdfFormFieldKind.Signature && widget.FieldName == name)
                        return new(page, widget.Left, widget.Bottom, widget.Right - widget.Left, widget.Top - widget.Bottom);
            return null;
        }

        internal static SigningChoices Read(PdfDocument document)
        {
            try
            {
                var signatures = PdfSignatureReader.Read(document);
                // The writer's own choice, so a field it would not sign doesn't count.
                string next = PdfDetachedSignatureWriter.FindAvailableSignatureFieldName(document);
                bool emptyField = signatures.Any(s => s.FieldName == next && !s.IsSigned);
                var level = PdfSignatureReader.ReadCertificationPermission(document);
                if (level == PdfSignatureCertificationPermission.NoChanges
                    || signatures.Any(s => s.IsSigned && s.FieldLockPermission == PdfSignatureLockPermission.NoChanges))
                    return new(false, false, emptyField, "Sign_Closed");
                if ((level.HasValue || signatures.Any(s => s.IsSigned)) && PdfDetachedSignatureWriter.RequestsFormAppearances(document))
                    return new(false, false, emptyField, "Sign_FormUnfinished");
                if (level.HasValue)
                    return new(emptyField, false, emptyField, emptyField ? "Sign_AlreadyCertified" : "Sign_CertifiedNoField")
                    {
                        Field = emptyField ? FindField(document, next) : null
                    };
                return signatures.Any(s => s.IsSigned)
                    ? new(true, false, emptyField, "Sign_AlreadySigned")
                    : new(true, true, emptyField, null);
            }
            // Signatures too damaged to read are left to the signing itself, which names what is wrong.
            catch (Exception error) when (error is InvalidOperationException or FormatException or NotSupportedException)
            {
                return new(true, true, false, null);
            }
        }

        /// <summary>What to tell the signer: why a choice is missing, and what this one means for later changes.</summary>
        internal IReadOnlyList<string> Notes(SigningKind kind, bool locks)
        {
            var notes = new List<string>();
            if (Limit is not null) notes.Add(Limit);
            if (!CanSign) return notes;
            if (kind == SigningKind.CertifyNoChanges || (kind == SigningKind.Regular && locks)) notes.Add("Sign_ClosedNote");
            else if (kind != SigningKind.Regular) notes.Add(HasEmptyField ? "Sign_FieldNote" : "Sign_NoFieldNote");
            return notes;
        }

        internal static PdfSignatureCertificationPermission? Level(SigningKind kind) =>
            kind == SigningKind.Regular ? null : (PdfSignatureCertificationPermission)(int)kind;
    }
}
