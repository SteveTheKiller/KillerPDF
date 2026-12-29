using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Objects;
using KillerPdf.Engine.Writing;

namespace KillerPdf.Engine.Documents;

/// <summary>One printed row: where it stands, what marks it on the page, and what it opens.</summary>
internal sealed record PdfTableOfContentsRow(
    int PageIndex, int Depth, IReadOnlyList<int> MarkedContentIds, string? ActualText,
    double X, double Y, double Width, double Height,
    int? TargetPageIndex, PdfDestination? Destination, string Description);

/// <summary>
/// Gives contents pages in a tagged document their place in its structure: a TOC element in front of
/// everything else, with every row's link inside it, so a screen reader meets the contents first.
/// </summary>
internal static class PdfTableOfContentsStructure
{
    /// <summary>
    /// Adds the links and structure for the first <paramref name="pageCount"/> pages. The heading is
    /// marked content 0 of page 0. <paramref name="headingText"/> says it when its letters can't be read in order.
    /// </summary>
    internal static byte[] Add(byte[] pages, int pageCount, IReadOnlyList<PdfTableOfContentsRow> rows, string? headingText)
    {
        PdfDocument document = PdfDocument.Open(pages);
        PdfPageTree tree = PdfPageTree.Read(document);
        var update = new PdfIncrementalUpdateBuilder(document);

        (PdfObject rootObject, PdfIndirectReference? foundRoot) = Resolve(document, tree.Catalog[Name("StructTreeRoot")]);
        PdfDictionary root = rootObject as PdfDictionary
            ?? throw new InvalidOperationException("The document structure-tree root is not a dictionary.");
        PdfIndirectReference rootReference = foundRoot ?? update.ReserveObject();
        List<PdfNumberTreeEntry> parents = root.TryGetValue(Name("ParentTree"), out PdfObject? parentTree)
            ? [.. PdfNumberTree.Read(document, parentTree)] : [];
        long nextKey = parents.Count == 0 ? 0 : checked(parents.Max(entry => entry.Key) + 1);
        if (root.TryGetValue(Name("ParentTreeNextKey"), out PdfObject? declared)
            && Resolve(document, declared).Value is PdfInteger next)
            nextKey = Math.Max(nextKey, next.Value);

        // The contents go in front of the document's own elements, inside its Document element if it has one.
        List<PdfObject> rootKids = Kids(document, root);
        PdfIndirectReference parentReference = rootReference;
        PdfDictionary? documentElement = null;
        if (rootKids.Count == 1 && Resolve(document, rootKids[0]) is
            { Value: PdfDictionary only, Reference: PdfIndirectReference onlyReference }
            && only.TryGetValue(Name("S"), out PdfObject? role)
            && Resolve(document, role).Value is PdfName roleName && roleName.ValueAsLatin1() == "Document")
        {
            documentElement = only;
            parentReference = onlyReference;
        }

        // PDF 2.0 names the element each row leads to. Its first element is where the target page starts.
        bool namesTargets = root.ContainsKey(Name("Namespaces"));
        var pageElements = Enumerable.Range(0, pageCount).Select(_ => new SortedDictionary<int, PdfObject>()).ToArray();
        var pageLinks = Enumerable.Range(0, pageCount).Select(_ => new List<PdfObject>()).ToArray();
        var linkParents = new List<(long Key, PdfIndirectReference Element)>();

        PdfIndirectReference contents = update.ReserveObject();
        PdfIndirectReference caption = update.ReserveObject();
        var captionEntries = new List<(string, PdfObject)> { ("Pg", tree.Pages[0].Reference), ("K", new PdfInteger(0)) };
        if (headingText is not null) captionEntries.Add(("ActualText", UnicodeString(headingText)));
        update.SetObject(caption, Element("Caption", contents, [.. captionEntries]));
        pageElements[0][0] = caption;

        var open = new Stack<(PdfIndirectReference Reference, PdfIndirectReference Parent, List<PdfObject> Kids)>();
        open.Push((contents, parentReference, [caption]));
        foreach (PdfTableOfContentsRow row in rows)
        {
            while (open.Count > row.Depth + 1) CloseLevel();
            while (open.Count < row.Depth + 1)
            {
                PdfIndirectReference nested = update.ReserveObject();
                open.Peek().Kids.Add(nested);
                open.Push((nested, open.Peek().Reference, []));
            }
            AddRow(row);
        }
        while (open.Count > 0) CloseLevel();

        for (int index = 0; index < pageCount; index++)
        {
            PdfPageTreeEntry page = tree.Pages[index];
            var entries = page.Dictionary.ToDictionary(entry => entry.Key, entry => entry.Value);
            if (pageElements[index].Count > 0)
            {
                entries[Name("StructParents")] = new PdfInteger(nextKey);
                parents.Add(new PdfNumberTreeEntry(nextKey++, new PdfArray(
                    Enumerable.Range(0, pageElements[index].Keys.Max() + 1).Select(id =>
                        pageElements[index].TryGetValue(id, out PdfObject? element) ? element : PdfNull.Instance))));
            }
            if (pageLinks[index].Count > 0) entries[Name("Annots")] = new PdfArray(pageLinks[index]);
            entries[Name("Tabs")] = Name("S");
            update.ReplaceObject(page.Reference.ObjectNumber, new PdfDictionary(entries));
        }
        parents.AddRange(linkParents.Select(link => new PdfNumberTreeEntry(link.Key, link.Element)));

        var rootEntries = root.ToDictionary(entry => entry.Key, entry => entry.Value);
        rootEntries[Name("ParentTree")] = update.AddObject(Dictionary(("Nums", new PdfArray(
            parents.OrderBy(entry => entry.Key).SelectMany(entry => new[] { new PdfInteger(entry.Key), entry.Value })))));
        rootEntries[Name("ParentTreeNextKey")] = new PdfInteger(nextKey);
        if (documentElement is null)
            rootEntries[Name("K")] = new PdfArray([contents, .. rootKids]);
        else
        {
            var entries = documentElement.ToDictionary(entry => entry.Key, entry => entry.Value);
            entries[Name("K")] = new PdfArray([contents, .. Kids(document, documentElement)]);
            update.ReplaceObject(parentReference.ObjectNumber, new PdfDictionary(entries));
        }
        if (foundRoot is not null)
            update.ReplaceObject(rootReference.ObjectNumber, new PdfDictionary(rootEntries));
        else
        {
            update.SetObject(rootReference, new PdfDictionary(rootEntries));
            var catalog = tree.Catalog.ToDictionary(entry => entry.Key, entry => entry.Value);
            catalog[Name("StructTreeRoot")] = rootReference;
            update.ReplaceObject(tree.CatalogReference.ObjectNumber, new PdfDictionary(catalog));
        }
        return update.Build();

        void CloseLevel()
        {
            (PdfIndirectReference reference, PdfIndirectReference parent, List<PdfObject> kids) = open.Pop();
            update.SetObject(reference, Element("TOC", parent, ("K", new PdfArray(kids))));
        }

        void AddRow(PdfTableOfContentsRow row)
        {
            PdfIndirectReference page = tree.Pages[row.PageIndex].Reference;
            PdfIndirectReference item = update.ReserveObject();
            PdfIndirectReference text = update.ReserveObject();
            open.Peek().Kids.Add(item);
            var kids = row.MarkedContentIds.Select(id => (PdfObject)new PdfInteger(id)).ToList();
            foreach (int id in row.MarkedContentIds) pageElements[row.PageIndex][id] = text;
            var itemEntries = new List<(string, PdfObject)>();
            PdfIndirectReference textParent = item;
            if (row.TargetPageIndex is int targetIndex)
            {
                PdfPageTreeEntry target = tree.Pages[targetIndex];
                PdfIndirectReference annotation = update.ReserveObject();
                PdfDestination view = row.Destination ?? PdfDestination.FitPage();
                PdfIndirectReference? first = namesTargets ? FirstElement(target) : null;
                PdfObject opens = view.ToArray(target.Reference);
                // PDF/UA-2 wants the structure element named too. A viewer that doesn't know it uses the page.
                if (first is not null)
                    opens = Dictionary(("S", Name("GoTo")), ("D", opens), ("SD", view.ToArray(first)));
                PdfDictionary link = PdfLinkAnnotationFactory.Create(row.X, row.Y, row.Width, row.Height, page, annotation,
                    new PdfLinkAppearance(), opens, isAction: first is not null, quads: null, metadata: null, row.Description);
                long key = nextKey++;
                update.SetObject(annotation, new PdfDictionary(
                    [.. link, new KeyValuePair<PdfName, PdfObject>(Name("StructParent"), new PdfInteger(key))]));
                linkParents.Add((key, text));
                pageLinks[row.PageIndex].Add(annotation);
                kids.Add(Dictionary(("Type", Name("OBJR")), ("Pg", page), ("Obj", annotation)));

                textParent = update.ReserveObject();
                update.SetObject(textParent, Element("Reference", item, ("K", text)));
                if (first is not null) itemEntries.Add(("Ref", new PdfArray([first])));
            }
            var textEntries = new List<(string, PdfObject)> { ("Pg", page), ("K", new PdfArray(kids)) };
            if (row.ActualText is not null) textEntries.Add(("ActualText", UnicodeString(row.ActualText)));
            update.SetObject(text, Element(row.TargetPageIndex.HasValue ? "Link" : "P", textParent, [.. textEntries]));
            itemEntries.Add(("K", row.TargetPageIndex.HasValue ? textParent : text));
            update.SetObject(item, Element("TOCI", open.Peek().Reference, [.. itemEntries]));
        }

        PdfIndirectReference? FirstElement(PdfPageTreeEntry page)
        {
            if (!page.Dictionary.TryGetValue(Name("StructParents"), out PdfObject? value)
                || Resolve(document, value).Value is not PdfInteger key) return null;
            PdfObject? elements = parents.FirstOrDefault(entry => entry.Key == key.Value)?.Value;
            return elements is not null && Resolve(document, elements).Value is PdfArray array
                ? array.OfType<PdfIndirectReference>().FirstOrDefault() : null;
        }
    }

    private static List<PdfObject> Kids(PdfDocument document, PdfDictionary element)
    {
        if (!element.TryGetValue(Name("K"), out PdfObject? value)) return [];
        return Resolve(document, value).Value switch
        {
            PdfNull => [],
            PdfArray array => [.. array],
            _ => [value]
        };
    }

    private static (PdfObject Value, PdfIndirectReference? Reference) Resolve(PdfDocument document, PdfObject value)
    {
        PdfIndirectReference? last = null;
        for (int depth = 0; value is PdfIndirectReference reference; depth++)
        {
            if (depth == 32) throw new InvalidOperationException("A structure-tree value is too deeply indirect.");
            last = reference;
            value = document.Resolve(reference);
        }
        return (value, last);
    }

    private static PdfDictionary Element(string type, PdfIndirectReference parent, params (string, PdfObject)[] entries) =>
        Dictionary([("Type", Name("StructElem")), ("S", Name(type)), ("P", parent), .. entries]);

    private static PdfDictionary Dictionary(params (string Name, PdfObject Value)[] entries) =>
        new(entries.Select(entry => new KeyValuePair<PdfName, PdfObject>(Name(entry.Name), entry.Value)));

    private static PdfString UnicodeString(string value) =>
        new([0xFE, 0xFF, .. PdfUnicodeEncoding.EncodeBigEndian(value)], PdfStringForm.Hexadecimal);

    private static PdfName Name(string value) => PdfPageTree.Name(value);
}
