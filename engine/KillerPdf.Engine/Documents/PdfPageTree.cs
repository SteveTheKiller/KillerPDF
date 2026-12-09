using System.Text;
using KillerPdf.Engine.Objects;

namespace KillerPdf.Engine.Documents;

internal sealed class PdfPageTree
{
    private static readonly PdfName RootName = Name("Root");
    private static readonly PdfName PagesName = Name("Pages");
    private static readonly PdfName KidsName = Name("Kids");
    private static readonly PdfName CountName = Name("Count");
    private static readonly PdfName ParentName = Name("Parent");
    private static readonly PdfName TypeName = Name("Type");
    private static readonly PdfName CatalogName = Name("Catalog");
    private static readonly PdfName PageName = Name("Page");
    private static readonly PdfName[] InheritableNames =
    [
        Name("Resources"), Name("MediaBox"), Name("CropBox"), Name("Rotate")
    ];
    private static readonly PdfDictionary EmptyInherited = new([]);
    private const int MaximumDepth = 256;
    internal const int MaximumPageCount = 1_000_000;

    private PdfPageTree(
        PdfIndirectReference catalogReference, PdfDictionary catalog,
        PdfIndirectReference rootReference, IReadOnlyList<PdfPageTreeEntry> pages)
    {
        CatalogReference = catalogReference;
        Catalog = catalog;
        RootReference = rootReference;
        Pages = pages;
    }

    internal PdfIndirectReference CatalogReference { get; }
    internal PdfDictionary Catalog { get; }
    internal PdfIndirectReference RootReference { get; }
    internal IReadOnlyList<PdfPageTreeEntry> Pages { get; }

    internal bool RecoveredCycle { get; private init; }

    /// <summary>Counts the tree reads of the calling thread, so tests can bound repeated reads.</summary>
    [ThreadStatic] internal static int ReadCountOnThisThread;

    /// <summary>Counts the whole-tree walks of the calling thread, so tests can see a cached read.</summary>
    [ThreadStatic] internal static int WalkCountOnThisThread;

    internal static PdfPageTree Read(PdfDocument document, bool allowCycleRecovery = false)
    {
        ArgumentNullException.ThrowIfNull(document);
        ReadCountOnThisThread++;
        return document.CachedPageTree(allowCycleRecovery, () => ReadUncached(document, allowCycleRecovery));
    }

    private static PdfPageTree ReadUncached(PdfDocument document, bool allowCycleRecovery)
    {
        try
        {
            PdfPageTree tree = ReadCore(document, allowCycleRecovery);
            if (tree.Pages.Count == 0 && document.TryRecoverPageTree())
                tree = ReadCore(document, allowCycleRecovery);
            document.MarkPageStructureRead();
            return tree;
        }
        catch (Exception exception) when (exception is InvalidOperationException or FormatException
            && document.TryRecoverPageTree())
        {
            PdfPageTree tree = ReadCore(document, allowCycleRecovery);
            document.MarkPageStructureRead();
            return tree;
        }
    }

    private static PdfPageTree ReadCore(PdfDocument document, bool allowCycleRecovery)
    {
        WalkCountOnThisThread++;
        PdfIndirectReference catalogReference = document.CrossReferences.TryGetTrailerValue(
            RootName, out PdfObject rootValue)
            ? rootValue as PdfIndirectReference
                ?? throw new InvalidOperationException("The trailer /Root is not an indirect reference.")
            : throw new InvalidOperationException("The PDF trailer has no /Root.");
        (PdfObject resolvedCatalog, PdfIndirectReference resolvedCatalogReference) =
            ResolveReference(catalogReference, "The document catalog");
        PdfDictionary catalog = resolvedCatalog as PdfDictionary
            ?? throw new InvalidOperationException("The document catalog is not a dictionary.");
        catalogReference = resolvedCatalogReference;
        if (document.UsesCompatibilityRecovery && !catalog.ContainsKey(PagesName)
            && (!catalog.TryGetValue(TypeName, out PdfObject? declaredType)
                || declaredType is not PdfName declaredName || !declaredName.Equals(CatalogName)))
        {
            throw new InvalidOperationException("The trailer /Root does not identify the document catalog.");
        }
        if (!catalog.TryGetValue(TypeName, out PdfObject? catalogTypeValue)
            || Resolve(catalogTypeValue) is not PdfName catalogType
            || !catalogType.Equals(CatalogName))
        {
            if (!document.UsesCompatibilityRecovery)
                throw new InvalidOperationException(
                    "The trailer /Root dictionary does not declare /Type /Catalog.");
        }
        PdfIndirectReference rootReference = catalog.TryGetValue(PagesName, out PdfObject pagesValue)
            ? pagesValue as PdfIndirectReference
                ?? throw new InvalidOperationException("The catalog /Pages is not an indirect reference.")
            : throw new InvalidOperationException("The document catalog has no /Pages tree.");
        (PdfObject resolvedRoot, PdfIndirectReference resolvedRootReference) =
            ResolveReference(rootReference, "The catalog /Pages tree");
        if (resolvedRoot is not PdfDictionary)
            throw new InvalidOperationException("The catalog /Pages is not a page-tree dictionary.");
        rootReference = resolvedRootReference;

        var pages = new List<PdfPageTreeEntry>();
        var active = new HashSet<(int ObjectNumber, int Generation)>();
        var visitedNodes = new HashSet<(int ObjectNumber, int Generation)>();
        bool recoveredCycle = false;
        Visit(rootReference, null, 0, EmptyInherited);
        return new PdfPageTree(catalogReference, catalog, rootReference, pages)
        {
            RecoveredCycle = recoveredCycle
        };

        int Visit(
            PdfIndirectReference reference, PdfIndirectReference? expectedParent, int depth,
            IReadOnlyDictionary<PdfName, PdfObject> inherited)
        {
            if (depth >= MaximumDepth)
                throw new InvalidOperationException("The page tree exceeds the supported nesting depth.");
            (PdfObject resolvedNode, PdfIndirectReference resolvedReference) =
                ResolveReference(reference, "A page-tree node");
            reference = resolvedReference;
            var key = (reference.ObjectNumber, reference.Generation);
            if (!active.Add(key))
            {
                if (allowCycleRecovery && document.UsesCompatibilityRecovery)
                {
                    recoveredCycle = true;
                    return 0;
                }
                throw new InvalidOperationException("The page tree contains a cycle.");
            }
            if (!visitedNodes.Add(key))
            {
                active.Remove(key);
                throw new InvalidOperationException(
                    "The page tree references the same node more than once.");
            }
            try
            {
                PdfDictionary node = resolvedNode switch
                {
                    PdfDictionary dictionary => dictionary,
                    PdfStream stream when document.UsesCompatibilityRecovery => stream.Dictionary,
                    _ => throw new InvalidOperationException("A page-tree reference is not a dictionary.")
                };
                if (expectedParent is null)
                {
                    if (node.ContainsKey(ParentName) && !document.UsesCompatibilityRecovery)
                        throw new InvalidOperationException(
                            "The root page-tree node contains a /Parent entry.");
                }
                else
                {
                    PdfIndirectReference? parent = node.TryGetValue(
                        ParentName, out PdfObject? parentValue)
                        ? parentValue as PdfIndirectReference
                        : null;
                    if (parent is null)
                    {
                        if (!document.UsesCompatibilityRecovery)
                            throw new InvalidOperationException(node.ContainsKey(ParentName)
                                ? "A non-root page-tree node /Parent is not an indirect reference."
                                : "A non-root page-tree node has no /Parent reference.");
                    }
                    else
                    {
                        (_, parent) = ResolveReference(
                            parent, "A page-tree node /Parent value");
                        if ((parent.ObjectNumber != expectedParent.ObjectNumber
                                || parent.Generation != expectedParent.Generation)
                            && !document.UsesCompatibilityRecovery)
                            throw new InvalidOperationException(
                                "A page-tree node /Parent does not identify the node that contains it.");
                    }
                }
                // At most four inheritable entries, so a small dictionary; a node that sets none of
                // them shares its parent's instead of copying it.
                var overrides = new PdfDictionary.Builder();
                bool overridden = false;
                foreach (PdfName name in InheritableNames)
                {
                    if (!node.TryGetValue(name, out PdfObject value)) continue;
                    if (!overridden)
                    {
                        foreach ((PdfName inheritedName, PdfObject inheritedValue) in inherited)
                            overrides.TryAdd(inheritedName, inheritedValue);
                        overridden = true;
                    }
                    overrides.Set(name, value);
                }
                IReadOnlyDictionary<PdfName, PdfObject> effective = overridden ? overrides.Build() : inherited;
                PdfObject type = document.UsesCompatibilityRecovery
                    ? node.ContainsKey(KidsName) ? PagesName : PageName
                    : node.TryGetValue(TypeName, out PdfObject? typeValue)
                        ? Resolve(typeValue)
                        : throw new InvalidOperationException("A page-tree node has no /Type value.");
                if (type is PdfName typeName && typeName.Equals(PageName))
                {
                    if ((node.ContainsKey(KidsName) || node.ContainsKey(CountName))
                        && !document.UsesCompatibilityRecovery)
                        throw new InvalidOperationException(
                            "A /Type /Page leaf contains page-tree /Kids or /Count entries.");
                    if (pages.Count >= MaximumPageCount)
                        throw new InvalidOperationException("The PDF contains too many pages.");
                    pages.Add(new PdfPageTreeEntry(pages.Count, reference, node, effective));
                    return 1;
                }
                if (type is not PdfName pagesType || !pagesType.Equals(PagesName))
                    throw new InvalidOperationException(
                        "A page-tree node /Type value is neither /Page nor /Pages.");
                PdfArray kids = node.TryGetValue(KidsName, out PdfObject kidsValue)
                    ? Resolve(kidsValue) as PdfArray
                        ?? throw new InvalidOperationException("A page-tree /Kids value is not an array.")
                    : throw new InvalidOperationException("A page-tree node has neither /Type /Page nor /Kids.");
                if (depth > 0 && kids.Count == 0 && !document.UsesCompatibilityRecovery)
                    throw new InvalidOperationException("A non-root page-tree /Kids array is empty.");
                PdfInteger? count = document.UsesCompatibilityRecovery ? null
                    : node.TryGetValue(CountName, out PdfObject? countValue)
                    ? Resolve(countValue) as PdfInteger
                        ?? throw new InvalidOperationException("A page-tree /Count value is not an integer.")
                    : throw new InvalidOperationException("A /Type /Pages node has no /Count value.");
                if (count?.Value < 0)
                    throw new InvalidOperationException("A page-tree /Count value is negative.");
                int actualCount = 0;
                foreach (PdfObject kid in kids)
                {
                    if (kid is PdfNull && document.UsesCompatibilityRecovery) continue;
                    if (kid is PdfIndirectReference kidReference
                        && document.UsesCompatibilityRecovery
                        && Resolve(kidReference) is PdfNull)
                        continue;
                    actualCount = checked(actualCount + Visit(kid as PdfIndirectReference
                        ?? throw new InvalidOperationException("A page-tree kid is not an indirect reference."),
                        reference, depth + 1, effective));
                }
                if (count is not null && count.Value != actualCount
                    && !document.UsesCompatibilityRecovery)
                    throw new InvalidOperationException(
                        "A page-tree /Count value does not match its descendant page count.");
                return actualCount;
            }
            finally
            {
                active.Remove(key);
            }
        }

        PdfObject Resolve(PdfObject value)
        {
            // Almost every value is direct or one reference away, so the cycle set starts at the second hop.
            PdfIndirectReference? first = null;
            HashSet<(int ObjectNumber, int Generation)>? visitedReferences = null;
            for (int depth = 0; value is PdfIndirectReference reference; depth++)
            {
                if (depth >= 32)
                    throw new InvalidOperationException(
                        "A page-tree structural value is too deeply indirect.");
                if (first is null) first = reference;
                else if (!(visitedReferences ??= [(first.ObjectNumber, first.Generation)])
                    .Add((reference.ObjectNumber, reference.Generation)))
                    throw new InvalidOperationException(
                        "A page-tree structural value contains an indirect-reference cycle.");
                value = document.Resolve(reference);
            }
            return value;
        }

        (PdfObject Value, PdfIndirectReference Reference) ResolveReference(
            PdfIndirectReference reference, string description)
        {
            PdfObject value = reference;
            PdfIndirectReference finalReference = reference;
            HashSet<(int ObjectNumber, int Generation)>? visitedReferences = null;
            for (int depth = 0; value is PdfIndirectReference current; depth++)
            {
                if (depth >= 32)
                    throw new InvalidOperationException(
                        $"{description} is too deeply indirect.");
                if (depth > 0 && !(visitedReferences ??= [(reference.ObjectNumber, reference.Generation)])
                    .Add((current.ObjectNumber, current.Generation)))
                    throw new InvalidOperationException(
                        $"{description} contains an indirect-reference cycle.");
                finalReference = current;
                value = document.Resolve(current);
            }
            return (value, finalReference);
        }
    }

    internal static PdfName Name(string value) => new(Encoding.ASCII.GetBytes(value));
}

internal sealed record PdfPageTreeEntry(
    int Index, PdfIndirectReference Reference, PdfDictionary Dictionary,
    IReadOnlyDictionary<PdfName, PdfObject> InheritedValues);
