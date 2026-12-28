using KillerPdf.Engine.CrossReference;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Syntax;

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
public static partial class PdfRevisionConsolidation
{
    /// <summary>
    /// Returns a single-revision rewrite of <paramref name="data"/> without unreachable objects, or
    /// <paramref name="data"/> itself when the document is signed or cannot be rewritten.
    /// </summary>
    public static byte[] Consolidate(byte[] data) =>
        TryConsolidate(data, null, out byte[] consolidated) ? consolidated : data;

    /// <summary>
    /// Folds the revisions of a document into one, and tells whether that worked. An encrypted document needs the
    /// password it was opened with, and stays encrypted.
    /// </summary>
    /// <param name="data">The edited document.</param>
    /// <param name="password">The password that opens it, or null when it needs none.</param>
    /// <param name="consolidated">The single revision, or <paramref name="data"/> when the result is false.</param>
    /// <returns>False when the document is signed or cannot be rewritten, so what an edit removed is still in it.</returns>
    public static bool TryConsolidate(byte[] data, string? password, out byte[] consolidated)
    {
        ArgumentNullException.ThrowIfNull(data);
        consolidated = data;
        try
        {
            PdfDocument document = Open(data, password);
            // A file that keeps its objects packed grows several times over when they are written out one by one.
            // That is only done when the packed form is refused: the file gets larger, but what the edit removed is gone.
            bool[] forms = document.CrossReferences.Values.Any(entry => entry.Type == PdfCrossReferenceEntryType.Compressed)
                ? [true, false] : [false];
            // A reference to an object that is not in the file means null. It is written as null only when the strict
            // rewrite refuses it.
            foreach (bool dangling in new[] { false, true })
                foreach (bool packed in forms)
                {
                    try
                    {
                        consolidated = Write(document, packed, dangling);
                        return true;
                    }
                    catch (Exception error) when (IsRefusal(error))
                    {
                        if (PdfRewriteRefusal.Matches(error)) return false;
                    }
                }
        }
        catch (Exception error) when (IsRefusal(error))
        {
            // It cannot be opened for a rewrite. The incremental save still makes the edit itself.
        }
        return false;
    }

    private static byte[] Write(PdfDocument document, bool packed, bool dangling) =>
        PdfDocumentWriter.Write(document, new PdfDocumentWriteOptions
        {
            PruneUnreachableObjects = true,
            ReplaceDanglingReferences = dangling,
            // A packed file can still call itself older than PDF 1.5, which that form needs.
            TargetVersion = packed && document.Header.Version.CompareTo(new PdfVersion(1, 5)) < 0 ? new PdfVersion(1, 5) : null,
            CrossReferenceFormat = packed ? PdfCrossReferenceFormat.Stream : PdfCrossReferenceFormat.Table,
            UseObjectStreams = packed,
            CompressStructuralStreams = packed
        });

    private static bool IsRefusal(Exception error) =>
        error is InvalidOperationException or FormatException or NotSupportedException;
}
