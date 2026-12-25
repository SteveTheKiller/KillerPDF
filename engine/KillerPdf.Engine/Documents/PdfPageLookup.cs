using KillerPdf.Engine.Objects;

namespace KillerPdf.Engine.Documents;

/// <summary>
/// Finds one page by the /Count values of the page tree, past the branches that can't hold it.
/// </summary>
/// <remarks>
/// It reads the nodes on the way to the page and the kids beside them, and gives up on anything
/// <see cref="PdfPageTree"/> would object to there. A branch it passed over stays unread, so this only
/// serves reads of a single page. Whatever edits, removes or redacts needs the whole tree.
/// </remarks>
internal static class PdfPageLookup
{
    private static readonly PdfName Root = PdfPageTree.Name("Root");
    private static readonly PdfName Type = PdfPageTree.Name("Type");
    private static readonly PdfName Catalog = PdfPageTree.Name("Catalog");
    private static readonly PdfName Pages = PdfPageTree.Name("Pages");
    private static readonly PdfName Page = PdfPageTree.Name("Page");
    private static readonly PdfName Kids = PdfPageTree.Name("Kids");
    private static readonly PdfName Count = PdfPageTree.Name("Count");
    private static readonly PdfName Parent = PdfPageTree.Name("Parent");
    private static readonly PdfName[] Inheritable =
    [
        PdfPageTree.Name("Resources"), PdfPageTree.Name("MediaBox"),
        PdfPageTree.Name("CropBox"), PdfPageTree.Name("Rotate")
    ];

    /// <summary>The page, or null when the whole tree has to be read to know it.</summary>
    internal static PdfPageTreeEntry? Find(PdfDocument document, int pageIndex)
    {
        // Compatibility recovery exists for files whose counts are wrong, so it doesn't go by them.
        if (document.UsesCompatibilityRecovery || pageIndex < 0) return null;
        try
        {
            return document.CrossReferences.TryGetTrailerValue(Root, out PdfObject catalogValue)
                && catalogValue is PdfIndirectReference catalogReference
                && document.Resolve(catalogReference) is PdfDictionary catalog
                && Is(catalog, Catalog) && catalog.TryGetValue(Pages, out PdfObject rootValue)
                && rootValue is PdfIndirectReference root
                    ? Find(document, root, pageIndex) : null;
        }
        catch (Exception error) when (error is InvalidOperationException or FormatException or NotSupportedException)
        {
            return null;
        }
    }

    private static PdfPageTreeEntry? Find(PdfDocument document, PdfIndirectReference reference, int pageIndex)
    {
        var seen = new HashSet<int>();
        var inherited = new Dictionary<PdfName, PdfObject>();
        PdfIndirectReference? parent = null;
        long skip = pageIndex, expected = -1;
        while (true)
        {
            if (!seen.Add(reference.ObjectNumber)
                || document.Resolve(reference) is not PdfDictionary node
                || !BelongsTo(node, parent)) return null;
            foreach (PdfName name in Inheritable)
                if (node.TryGetValue(name, out PdfObject value)) inherited[name] = value;
            if (HeldPages(document, node) is not { } count || expected >= 0 && count != expected) return null;
            if (Is(node, Page))
                return skip == 0 ? new PdfPageTreeEntry(pageIndex, reference, node, new PdfDictionary(inherited)) : null;
            if (skip >= count || !node.TryGetValue(Kids, out PdfObject kidsValue)
                || Direct(document, kidsValue) is not PdfArray kids) return null;

            PdfIndirectReference? next = null;
            long before = 0, total = 0;
            // No node is without a page, so as many kids as pages means one page each.
            if (kids.Count == count)
            {
                (next, before, expected) = (kids[(int)skip] as PdfIndirectReference, skip, 1);
                total = count;
            }
            else
                foreach (PdfObject kid in kids)
                {
                    if (kid is not PdfIndirectReference kidReference
                        || document.Resolve(kidReference) is not PdfDictionary dictionary
                        || !BelongsTo(dictionary, reference)
                        || HeldPages(document, dictionary) is not { } held) return null;
                    if (next is null && skip < total + held) (next, before, expected) = (kidReference, total, held);
                    if ((total += held) > count) return null;
                }
            if (next is null || total != count) return null;
            skip -= before;
            parent = reference;
            reference = next;
        }
    }

    private static bool Is(PdfDictionary dictionary, PdfName type) =>
        dictionary.TryGetValue(Type, out PdfObject value) && value is PdfName name && name.Equals(type);

    private static bool BelongsTo(PdfDictionary node, PdfIndirectReference? parent) =>
        node.TryGetValue(Parent, out PdfObject value)
            ? parent is not null && value is PdfIndirectReference named
                && named.ObjectNumber == parent.ObjectNumber && named.Generation == parent.Generation
            : parent is null;

    // How many pages a node says it holds: one for a page, /Count for a branch, null for neither.
    private static long? HeldPages(PdfDocument document, PdfDictionary node)
    {
        if (Is(node, Page)) return node.ContainsKey(Kids) || node.ContainsKey(Count) ? null : 1;
        return Is(node, Pages) && node.TryGetValue(Count, out PdfObject value)
            && Direct(document, value) is PdfInteger { Value: > 0 and <= PdfPageTree.MaximumPageCount } count
                ? count.Value : null;
    }

    private static PdfObject Direct(PdfDocument document, PdfObject value) =>
        value is PdfIndirectReference reference ? document.Resolve(reference) : value;
}
