using System.Text;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Objects;
using KillerPdf.Engine.Writing;
using static KillerPdf.Engine.Editing.PdfFormFlattener;

namespace KillerPdf.Engine.Editing;

/// <summary>Paints the visible markup annotations (ink, shapes, highlights, notes, stamps, free text and
/// measurements) into their pages from their normal appearances, and takes them off the pages. Form fields, links
/// and pop-ups stay as they are. Used before a step that rebuilds pages from their content, such as imposition,
/// which would otherwise leave the annotations behind.</summary>
public static class PdfAnnotationFlattener
{
    private static readonly PdfName AnnotsName = Name("Annots");
    private static readonly PdfName ContentsName = Name("Contents");
    private static readonly PdfName ResourcesName = Name("Resources");
    private static readonly PdfName XObjectName = Name("XObject");

    /// <summary>The document with its markup painted in, or its own bytes when there is none to paint.</summary>
    public static byte[] Flatten(PdfDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        PdfPageTree tree = PdfPageTree.Read(document);
        var update = new PdfIncrementalUpdateBuilder(document);
        var importer = new PdfObjectGraphImporter(document, update, []);
        bool changed = false;
        int resourceNumber = 1;
        foreach (PdfPageTreeEntry page in tree.Pages)
        {
            if (!page.Dictionary.TryGetValue(AnnotsName, out PdfObject? annotsValue)
                || Resolve(document, annotsValue) is not PdfArray annots || annots.Count == 0) continue;
            var kept = new List<PdfObject>();
            var commands = new StringBuilder("Q\n/Artifact BMC\n");
            PdfDictionary resources = EffectiveResources(document, page);
            var resourceEntries = resources.ToDictionary(item => item.Key, item => item.Value);
            var xObjects = resourceEntries.TryGetValue(XObjectName, out PdfObject? xObjectValue)
                && Resolve(document, xObjectValue) is PdfDictionary existing
                ? existing.ToDictionary(item => item.Key, item => item.Value)
                : new Dictionary<PdfName, PdfObject>();
            int painted = 0;
            foreach (PdfObject entry in annots)
            {
                if (Paint(entry) is not { } placed) { kept.Add(entry); continue; }
                PdfName resource;
                do resource = Name("KpfMark" + resourceNumber++);
                while (xObjects.ContainsKey(resource));
                xObjects[resource] = importer.Import(placed.Appearance);
                commands.Append("q ").Append(Number(placed.ScaleX)).Append(" 0 0 ").Append(Number(placed.ScaleY)).Append(' ')
                    .Append(Number(placed.X)).Append(' ').Append(Number(placed.Y)).Append(" cm /")
                    .Append(resource.ValueAsLatin1()).Append(" Do Q\n");
                painted++;
            }
            if (painted == 0) continue;
            changed = true;
            commands.Append("EMC\n");
            resourceEntries[XObjectName] = new PdfDictionary(xObjects);
            PdfIndirectReference overlay = update.AddObject(new PdfStream(new PdfDictionary([]), Encoding.ASCII.GetBytes(commands.ToString())));
            PdfIndirectReference saveState = update.AddObject(new PdfStream(new PdfDictionary([]), "q\n"u8));
            PdfObject contents = page.Dictionary.TryGetValue(ContentsName, out PdfObject? existingContents)
                ? Resolve(document, existingContents) is PdfArray array
                    ? new PdfArray(new PdfObject[] { saveState }.Concat(array).Append(overlay))
                    : new PdfArray([saveState, existingContents, overlay])
                : new PdfArray([saveState, overlay]);
            var pageEntries = page.Dictionary.ToDictionary(item => item.Key, item => item.Value);
            pageEntries[ResourcesName] = new PdfDictionary(resourceEntries);
            pageEntries[ContentsName] = contents;
            if (kept.Count > 0) pageEntries[AnnotsName] = new PdfArray(kept);
            else pageEntries.Remove(AnnotsName);
            update.ReplaceObject(page.Reference.ObjectNumber, new PdfDictionary(pageEntries));
        }
        return changed ? update.Build() : document.Source.ToArray();

        // Where an annotation's appearance goes on the page, or null when it is not markup that shows.
        (PdfObject Appearance, double ScaleX, double ScaleY, double X, double Y)? Paint(PdfObject entry)
        {
            if (Resolve(document, entry) is not PdfDictionary annotation) return null;
            string subtype = annotation.TryGetValue(Name("Subtype"), out PdfObject? s) && Resolve(document, s) is PdfName name ? name.ValueAsLatin1() : "";
            if (subtype is "" or "Widget" or "Link" or "Popup") return null;
            long flags = annotation.TryGetValue(Name("F"), out PdfObject? f) && Resolve(document, f) is PdfInteger flag ? flag.Value : 0;
            if ((flags & 2) != 0) return null;
            if (!annotation.TryGetValue(Name("AP"), out PdfObject? ap) || Resolve(document, ap) is not PdfDictionary appearances
                || !appearances.TryGetValue(Name("N"), out PdfObject? normal)) return null;
            PdfObject chosen = normal;
            if (Resolve(document, normal) is PdfDictionary states)
            {
                if (!annotation.TryGetValue(Name("AS"), out PdfObject? asValue) || Resolve(document, asValue) is not PdfName state
                    || !states.TryGetValue(state, out PdfObject? selected)) return null;
                chosen = selected;
            }
            if (Resolve(document, chosen) is not PdfStream stream) return null;
            if (!annotation.TryGetValue(Name("Rect"), out PdfObject? rectValue) || Resolve(document, rectValue) is not PdfArray rect || rect.Count != 4) return null;
            double[] r = [.. rect.Select(v => Resolve(document, v) switch { PdfInteger i => (double)i.Value, PdfReal real => real.Value, _ => double.NaN })];
            if (r.Any(v => !double.IsFinite(v))) return null;
            double left = Math.Min(r[0], r[2]), bottom = Math.Min(r[1], r[3]), right = Math.Max(r[0], r[2]), top = Math.Max(r[1], r[3]);
            double bl, bb, br, bt;
            // An appearance without usable geometry stays an annotation instead of stopping the rest.
            try { (bl, bb, br, bt) = TransformedBounds(document, stream, subtype); }
            catch (InvalidOperationException) { return null; }
            if (br - bl <= 0 || bt - bb <= 0 || right - left <= 0 || top - bottom <= 0) return null;
            double scaleX = (right - left) / (br - bl), scaleY = (top - bottom) / (bt - bb);
            return (chosen, scaleX, scaleY, left - bl * scaleX, bottom - bb * scaleY);
        }
    }
}
