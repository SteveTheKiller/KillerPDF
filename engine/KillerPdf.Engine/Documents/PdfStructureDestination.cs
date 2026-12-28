using KillerPdf.Engine.Objects;

namespace KillerPdf.Engine.Documents;

/// <summary>
/// Finds the page behind a destination. PDF 2.0 lets one name a structure element instead of a page,
/// as PDF/UA-2 documents do, and such an element is on the page its content is on.
/// </summary>
internal static class PdfStructureDestination
{
    private const int MaximumElements = 4096;

    /// <summary>The index of the page a destination's first value stands for, or null when it leads nowhere.</summary>
    internal static int? PageIndex(PdfDocument document, PdfIndirectReference target,
        IReadOnlyDictionary<(int ObjectNumber, int Generation), int> pages)
    {
        if (pages.TryGetValue((target.ObjectNumber, target.Generation), out int page)) return page;
        var waiting = new Stack<PdfObject>([target]);
        var seen = new HashSet<(int, int)>();
        while (waiting.TryPop(out PdfObject? value) && seen.Count < MaximumElements)
        {
            if (value is PdfIndirectReference reference)
            {
                if (!seen.Add((reference.ObjectNumber, reference.Generation))) continue;
                try { value = document.Resolve(reference); }
                catch (Exception error) when (PdfReaderDamage.Is(error)) { continue; }
                if (value is PdfIndirectReference)
                {
                    waiting.Push(value);
                    continue;
                }
            }
            if (value is PdfArray array)
            {
                for (int index = array.Count - 1; index >= 0; index--)
                    if (array[index] is not PdfInteger) waiting.Push(array[index]);
                continue;
            }
            if (value is not PdfDictionary element) continue;
            if (element.TryGetValue(Name("Pg"), out PdfObject? held) && held is PdfIndirectReference on
                && pages.TryGetValue((on.ObjectNumber, on.Generation), out page)) return page;
            if (element.ContainsKey(Name("S")) && element.TryGetValue(Name("K"), out PdfObject? kids)
                && kids is not PdfInteger) waiting.Push(kids);
        }
        return null;
    }

    private static PdfName Name(string value) => PdfPageTree.Name(value);
}
