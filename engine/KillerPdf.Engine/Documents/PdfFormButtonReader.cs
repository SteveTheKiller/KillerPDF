using KillerPdf.Engine.Objects;

namespace KillerPdf.Engine.Documents;

/// <summary>What one step of a push button's action does.</summary>
public enum PdfFormButtonStepKind
{
    /// <summary>The step is one that is never carried out, such as a script or sending the form's data.</summary>
    Unsupported,
    /// <summary>Opens <see cref="PdfFormButtonStep.Uri"/>, which the caller still has to check.</summary>
    OpenUri,
    /// <summary>Goes to <see cref="PdfFormButtonStep.PageIndex"/>.</summary>
    GoToPage,
    /// <summary>Goes to the next page.</summary>
    NextPage,
    /// <summary>Goes to the previous page.</summary>
    PreviousPage,
    /// <summary>Goes to the first page.</summary>
    FirstPage,
    /// <summary>Goes to the last page.</summary>
    LastPage,
    /// <summary>Gives <see cref="PdfFormButtonStep.Fields"/> their default values.</summary>
    ResetForm
}

/// <summary>One step of a push button's action, read without carrying it out.</summary>
public sealed record PdfFormButtonStep(PdfFormButtonStepKind Kind, string ActionType)
{
    /// <summary>Gets the address as the file holds it.</summary>
    public string? Uri { get; init; }
    /// <summary>Gets the zero-based page to go to.</summary>
    public int? PageIndex { get; init; }
    /// <summary>Gets the full names of the fields a reset clears.</summary>
    public IReadOnlyList<string> Fields { get; init; } = [];
}

public sealed partial class PdfLinkReader
{
    private const int MostSteps = 64;

    /// <summary>
    /// Reads what pressing a push button asks for, step by step in its order. The button is named by its
    /// place in the page's annotations. Only an action that belongs to a press is read: the button's own,
    /// or else the one for letting go of it or pressing it down. Empty when there is none.
    /// </summary>
    public IReadOnlyList<PdfFormButtonStep> ReadButtonSteps(int pageIndex, int annotationIndex)
    {
        if (pageIndex < 0 || pageIndex >= _tree.Pages.Count)
            throw new ArgumentOutOfRangeException(nameof(pageIndex));
        if (!_tree.Pages[pageIndex].Dictionary.TryGetValue(AnnotsName, out PdfObject? annotationsValue)
            || Resolve(_document, annotationsValue, "A page /Annots value") is not PdfArray annotations
            || annotationIndex < 0 || annotationIndex >= annotations.Count
            || Resolve(_document, annotations[annotationIndex], "A page annotation") is not PdfDictionary button)
            return [];
        if (!button.TryGetValue(ActionName, out PdfObject? action))
        {
            if (!button.TryGetValue(Name("AA"), out PdfObject? additionalValue)
                || Resolve(_document, additionalValue, "A button /AA value") is not PdfDictionary additional
                || !(additional.TryGetValue(Name("U"), out action) || additional.TryGetValue(Name("D"), out action)))
                return [];
        }
        var steps = new List<PdfFormButtonStep>();
        ReadSteps(action, steps, []);
        return steps;
    }

    private void ReadSteps(PdfObject value, List<PdfFormButtonStep> steps, HashSet<(int, int)> active)
    {
        string type = "Unknown";
        // Steps past the cap are not run, and one Unsupported step says so instead of their being dropped unseen.
        if (steps.Count >= MostSteps)
        {
            if (steps.Count == MostSteps) steps.Add(new(PdfFormButtonStepKind.Unsupported, "TooManySteps"));
            return;
        }
        (int, int)? identity = value is PdfIndirectReference reference
            ? (reference.ObjectNumber, reference.Generation) : null;
        if (active.Count >= MostSteps || (identity is { } own && !active.Add(own)))
        {
            steps.Add(new(PdfFormButtonStepKind.Unsupported, "Circular"));
            return;
        }
        PdfObject? next = null;
        try
        {
            PdfObject resolved = Resolve(_document, value, "A button action");
            if (resolved is PdfArray several)
            {
                foreach (PdfObject item in several) ReadSteps(item, steps, active);
            }
            else if (resolved is PdfDictionary action)
            {
                if (action.TryGetValue(ActionTypeName, out PdfObject? typeValue)
                    && Resolve(_document, typeValue, "An action type") is PdfName typeName)
                    type = typeName.ValueAsLatin1();
                steps.Add(ReadStep(action, type) ?? new(PdfFormButtonStepKind.Unsupported, type));
                action.TryGetValue(Name("Next"), out next);
            }
            else steps.Add(new(PdfFormButtonStepKind.Unsupported, type));
        }
        catch (Exception error) when (PdfReaderDamage.Is(error))
        {
            steps.Add(new(PdfFormButtonStepKind.Unsupported, type));
        }
        if (next is not null) ReadSteps(next, steps, active);
        if (identity is { } done) active.Remove(done);
    }

    private PdfFormButtonStep? ReadStep(PdfDictionary action, string type)
    {
        switch (type)
        {
            case "URI":
                return action.TryGetValue(UriName, out PdfObject? uriValue)
                    && Resolve(_document, uriValue, "A button URI") is PdfString uri
                    ? new(PdfFormButtonStepKind.OpenUri, type) { Uri = PdfUnicodeEncoding.DecodeTextString(uri.Bytes.Span, "A button URI") }
                    : null;
            case "GoTo":
                return action.TryGetValue(DName, out PdfObject? destination)
                    && ResolveDestination(_document, destination, _pages.Value, _named.Value).PageIndex is int page
                    ? new(PdfFormButtonStepKind.GoToPage, type) { PageIndex = page } : null;
            case "Named":
                return action.TryGetValue(Name("N"), out PdfObject? nameValue)
                    && Resolve(_document, nameValue, "A named action") is PdfName name
                    ? name.ValueAsLatin1() switch
                    {
                        "NextPage" => new(PdfFormButtonStepKind.NextPage, type),
                        "PrevPage" => new(PdfFormButtonStepKind.PreviousPage, type),
                        "FirstPage" => new(PdfFormButtonStepKind.FirstPage, type),
                        "LastPage" => new(PdfFormButtonStepKind.LastPage, type),
                        _ => null
                    } : null;
            case "ResetForm":
                return new(PdfFormButtonStepKind.ResetForm, type) { Fields = ResetFields(action) };
            default:
                return null;
        }
    }

    // The fields of a reset: those it names with everything under them, all but those when its first flag is
    // set, or every field when it names none. Push buttons and signatures hold no value to reset.
    private List<string> ResetFields(PdfDictionary action)
    {
        var fields = new List<(string Name, int ObjectNumber, bool HasValue)>();
        if (_tree.Catalog.TryGetValue(Name("AcroForm"), out PdfObject? formValue)
            && Resolve(_document, formValue, "The catalog /AcroForm value") is PdfDictionary form
            && form.TryGetValue(Name("Fields"), out PdfObject? rootsValue)
            && Resolve(_document, rootsValue, "The AcroForm /Fields value") is PdfArray roots)
        {
            var visited = new HashSet<(int, int)>();
            foreach (PdfObject root in roots) Visit(root, string.Empty, null, 0, 0, visited);
        }

        bool excludes = action.TryGetValue(Name("Flags"), out PdfObject? flagsValue)
            && Resolve(_document, flagsValue, "A reset /Flags value") is PdfInteger flags && (flags.Value & 1) != 0;
        var all = fields.Where(field => field.HasValue).Select(field => field.Name).Distinct(StringComparer.Ordinal);
        if (!action.TryGetValue(Name("Fields"), out PdfObject? namedValue)
            || Resolve(_document, namedValue, "A reset /Fields value") is not PdfArray named) return [.. all];

        var names = new List<string>();
        foreach (PdfObject item in named)
        {
            if (item is PdfIndirectReference reference
                && fields.FirstOrDefault(field => field.ObjectNumber == reference.ObjectNumber).Name is { } found) names.Add(found);
            else if (Resolve(_document, item, "A reset field") is PdfString text)
                names.Add(PdfUnicodeEncoding.DecodeTextString(text.Bytes.Span, "A reset field name"));
        }
        bool IsNamed(string field) => names.Any(name => field == name || field.StartsWith(name + ".", StringComparison.Ordinal));
        return [.. all.Where(field => IsNamed(field) != excludes)];

        void Visit(PdfObject value, string inherited, string? type, long flags, int depth, HashSet<(int, int)> visited)
        {
            if (depth >= 256 || fields.Count >= 4096) return;
            int number = 0;
            if (value is PdfIndirectReference reference)
            {
                if (!visited.Add((reference.ObjectNumber, reference.Generation))) return;
                number = reference.ObjectNumber;
            }
            if (Resolve(_document, value, "An AcroForm field") is not PdfDictionary field) return;
            string name = inherited;
            if (field.TryGetValue(Name("T"), out PdfObject? partial)
                && Resolve(_document, partial, "An AcroForm field /T value") is PdfString own)
            {
                string text = PdfUnicodeEncoding.DecodeTextString(own.Bytes.Span, "An AcroForm field /T value");
                name = name.Length == 0 ? text : name + "." + text;
            }
            if (field.TryGetValue(Name("FT"), out PdfObject? typeValue)
                && Resolve(_document, typeValue, "An AcroForm field /FT value") is PdfName typeName) type = typeName.ValueAsLatin1();
            if (field.TryGetValue(Name("Ff"), out PdfObject? fieldFlags)
                && Resolve(_document, fieldFlags, "An AcroForm field /Ff value") is PdfInteger set) flags = set.Value;
            PdfArray? kids = field.TryGetValue(KidsName, out PdfObject? kidsValue)
                ? Resolve(_document, kidsValue, "An AcroForm field /Kids value") as PdfArray : null;
            bool isGroup = kids?.Any(kid => Resolve(_document, kid, "An AcroForm field /Kids entry")
                is PdfDictionary child && child.ContainsKey(Name("T"))) == true;
            if (name.Length > 0)
                fields.Add((name, number, !isGroup && type is ("Tx" or "Ch" or "Btn")
                    && !(type == "Btn" && (flags & (1 << 16)) != 0)));
            if (kids is null) return;
            // The widgets of a field are named after it, so one of them can stand for it in the list too.
            foreach (PdfObject kid in kids)
                if (isGroup) Visit(kid, name, type, flags, depth + 1, visited);
                else if (kid is PdfIndirectReference widget) fields.Add((name, widget.ObjectNumber, false));
        }
    }

    private static readonly PdfName KidsName = Name("Kids");
}
