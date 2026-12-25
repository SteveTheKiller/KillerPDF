using KillerPdf.Engine.CrossReference;
using KillerPdf.Engine.Documents;

namespace KillerPdf.Engine.Writing;

/// <summary>
/// Folds an edited document's revisions into one, so content a destructive edit removed (a deleted
/// page, a removed link, text under a cover) is not left behind in an earlier revision of the file.
/// </summary>
/// <remarks>
/// An incremental update keeps every earlier revision, and anyone can recover one by cutting the file at
/// an earlier %%EOF. A full rewrite drops objects nothing references any more. A signed document, or one
/// with Reader usage rights, keeps its incremental form, because the rewrite would invalidate them.
/// </remarks>
public static class PdfRevisionConsolidation
{
    /// <summary>
    /// Returns a single-revision rewrite of <paramref name="data"/> without unreachable objects, or
    /// <paramref name="data"/> itself when the document is signed or cannot be rewritten.
    /// </summary>
    public static byte[] Consolidate(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        try
        {
            PdfDocument document = PdfDocument.Open(data);
            // A file that keeps its objects packed grows several times over when they are written out one by one.
            if (document.CrossReferences.Values.Any(entry => entry.Type == PdfCrossReferenceEntryType.Compressed))
            {
                try
                {
                    return Write(document, packed: true);
                }
                catch (Exception error) when (IsRefusal(error))
                {
                    // Such a file can still call itself older than PDF 1.5, which the packed form needs. Written out
                    // one by one it gets larger, but what the edit removed is gone.
                }
            }
            return Write(document, packed: false);
        }
        catch (Exception error) when (IsRefusal(error))
        {
            // Signed files and graphs the writer cannot rewrite (some damaged or encrypted files) keep the
            // incremental save, which still makes the edit itself.
            return data;
        }
    }

    private static byte[] Write(PdfDocument document, bool packed) =>
        PdfDocumentWriter.Write(document, new PdfDocumentWriteOptions
        {
            PruneUnreachableObjects = true,
            CrossReferenceFormat = packed ? PdfCrossReferenceFormat.Stream : PdfCrossReferenceFormat.Table,
            UseObjectStreams = packed,
            CompressStructuralStreams = packed
        });

    private static bool IsRefusal(Exception error) =>
        error is InvalidOperationException or FormatException or NotSupportedException;
}
