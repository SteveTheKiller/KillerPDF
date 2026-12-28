using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Objects;
using KillerPdf.Engine.Writing;

namespace KillerPdf.Engine.Editing;

public sealed partial class PdfIncrementalPageEditor
{
    private IEnumerable<PdfPageTreeEntry> RemovedPages()
    {
        HashSet<int> kept = [.. _pages.Where(page => page.Entry is not null).Select(page => page.Entry!.Reference.ObjectNumber)];
        return _tree.Pages.Where(page => !kept.Contains(page.Reference.ObjectNumber));
    }

    // A bookmark, a link, a tag or a named place can still lead to a removed page, and would keep all of it in the
    // file. What they lead to is left as an empty page outside the page list.
    private void EmptyRemovedPages(PdfIncrementalUpdateBuilder update, PdfIndirectReference root)
    {
        foreach (PdfPageTreeEntry page in RemovedPages())
            update.ReplaceObject(page.Reference.ObjectNumber, Dictionary(
                ("Type", Name("Page")), ("Parent", root), ("Resources", new PdfDictionary([])),
                ("MediaBox", page.InheritedValues.TryGetValue(MediaBoxName, out PdfObject? box) ? box : Rectangle(0, 0, 612, 792))));
    }

    // The document's form lists the fields of every page, so those of a removed page would stay with their values.
    // A field that also stands on another page keeps its value there.
    private byte[] RemoveFieldsOfRemovedPages(byte[] source)
    {
        HashSet<int> widgets = [];
        foreach (PdfPageTreeEntry page in RemovedPages()) widgets.UnionWith(AnnotationNumbers(_document, page));
        widgets.ExceptWith(_movedWidgets.Select(moved => moved.Widget.ObjectNumber));
        if (widgets.Count == 0 || !_tree.Catalog.ContainsKey(AcroFormName)) return source;

        PdfDocument document = _document.CaptureEncryption() is { } encryption
            ? PdfDocument.OpenWithEncryption(source, encryption) : PdfDocument.Open(source);
        PdfPageTree tree = PdfPageTree.Read(document);
        foreach (PdfPageTreeEntry page in tree.Pages) widgets.ExceptWith(AnnotationNumbers(document, page));
        if (!tree.Catalog.TryGetValue(AcroFormName, out PdfObject? formValue)) return source;
        var (form, formReference) = ResolveCatalogWithIdentity(document, formValue, "The /AcroForm");
        if (form is not PdfDictionary acroForm || !acroForm.TryGetValue(FieldsName, out PdfObject? fieldsValue)
            || ResolveCatalogValue(document, fieldsValue, "The /AcroForm /Fields value") is not PdfArray fields) return source;

        var update = new PdfIncrementalUpdateBuilder(document, permissionsCheckedByCaller: true);
        if (Prune(fields, null, 0) is not { } remaining) return source;
        var replacements = new Dictionary<PdfName, PdfObject> { [FieldsName] = remaining };
        PdfName order = Name("CO");
        if (acroForm.TryGetValue(order, out PdfObject? orderValue)
            && ResolveCatalogValue(document, orderValue, "The /AcroForm /CO value") is PdfArray calculated)
            replacements[order] = new PdfArray(calculated.Where(item =>
                item is not PdfIndirectReference reference || !widgets.Contains(reference.ObjectNumber)));
        // The XFA form repeats every value and would no longer match the fields.
        PdfDictionary changed = ReplaceMany(acroForm, replacements, [XfaName]);
        if (formReference is not null) update.ReplaceObject(formReference.ObjectNumber, changed);
        else update.ReplaceObject(tree.CatalogReference.ObjectNumber, ReplaceMany(tree.Catalog,
            new Dictionary<PdfName, PdfObject> { [AcroFormName] = changed }));
        return update.Build();

        PdfArray? Prune(PdfArray kids, PdfObject? inheritedType, int depth)
        {
            if (depth > 64) throw new NotSupportedException("The form field hierarchy is too deep.");
            bool lost = false;
            var kept = new List<PdfObject>(kids.Count);
            foreach (PdfObject kid in kids)
            {
                if (kid is not PdfIndirectReference reference
                    || ResolveCatalogValue(document, kid, "A form field") is not PdfDictionary field)
                {
                    kept.Add(kid);
                    continue;
                }
                PdfObject? type = field.TryGetValue(FieldTypeName, out PdfObject? own) ? own : inheritedType;
                // A signature belongs to the document, whatever page shows it.
                bool signed = type is PdfName kind && kind.ValueAsLatin1() == "Sig" && field.ContainsKey(Name("V"));
                if (!signed && widgets.Contains(reference.ObjectNumber))
                {
                    lost = true;
                    continue;
                }
                if (!signed && field.TryGetValue(KidsName, out PdfObject? childrenValue)
                    && ResolveCatalogValue(document, childrenValue, "A form field's /Kids value") is PdfArray children
                    && Prune(children, type, depth + 1) is { } remainingChildren)
                {
                    lost = true;
                    if (remainingChildren.Count == 0)
                    {
                        widgets.Add(reference.ObjectNumber);
                        continue;
                    }
                    update.ReplaceObject(reference.ObjectNumber, ReplaceMany(field,
                        new Dictionary<PdfName, PdfObject> { [KidsName] = remainingChildren }));
                }
                kept.Add(kid);
            }
            return lost ? new PdfArray(kept) : null;
        }
    }

    private static IEnumerable<int> AnnotationNumbers(PdfDocument document, PdfPageTreeEntry page) =>
        page.Dictionary.TryGetValue(AnnotsName, out PdfObject? value)
            && ResolveCatalogValue(document, value, "A page /Annots value") is PdfArray annotations
            ? annotations.OfType<PdfIndirectReference>().Select(reference => reference.ObjectNumber) : [];
}
