using KillerPdf.Engine.Signing;

namespace KillerPDF.Services
{
    internal static class SignatureStatus
    {
        // The string keys for a signature's status, in the panel and in the report. A broken certification
        // or lock already says that the document changed, so nothing trails it.
        internal static string[] Keys(PdfSignatureInspectionEntry entry)
        {
            string verdict = entry.Verdict switch
            {
                PdfSignatureVerdict.Unsigned => "Str_Panel_SigUnsigned",
                PdfSignatureVerdict.CertificationBroken => "Str_Panel_SigCertBroken",
                PdfSignatureVerdict.LockBroken => "Str_Panel_SigLockBroken",
                PdfSignatureVerdict.Invalid => "Str_Panel_SigInvalid",
                PdfSignatureVerdict.CertificateRevoked => "Str_Panel_SigRevoked",
                PdfSignatureVerdict.CertificateNotYetValid => "Str_Panel_SigNotYetValid",
                PdfSignatureVerdict.CertificateNotTrusted => "Str_Panel_SigNotTrusted",
                PdfSignatureVerdict.Valid => "Str_Panel_SigValid",
                _ => "Str_Panel_SigIncomplete",
            };
            bool saysMore = entry.Verdict is PdfSignatureVerdict.Unsigned or PdfSignatureVerdict.CertificationBroken or PdfSignatureVerdict.LockBroken;
            return entry.Revision?.HasLaterChanges == true && !saysMore ? [verdict, "Str_Panel_SigChanged"] : [verdict];
        }
    }
}
