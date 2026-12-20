using System.Collections.Generic;
using System.Linq;
using KillerPdf.Engine.Documents;

namespace KillerPDF.Services;

/// <summary>What pressing a form's push button may do, the same on every system. A button opens a web or mail
/// address, goes to a page or resets the form. Scripts, sending the form's data, importing data and starting a
/// program are never carried out.</summary>
internal static class FormButtons
{
    /// <summary>The steps to carry out, or null when the button asks for something that is not supported. Such a
    /// button does nothing at all, because half of what it was made for could leave the form in a state its
    /// author never meant.</summary>
    internal static IReadOnlyList<PdfFormButtonStep>? ToRun(IReadOnlyList<PdfFormButtonStep> steps) =>
        steps.Any(step => step.Kind == PdfFormButtonStepKind.Unsupported)
        // One press opens one address. A file could chain dozens.
        || steps.Count(step => step.Kind == PdfFormButtonStepKind.OpenUri) > 1 ? null : steps;

    /// <summary>The page a step goes to from the page its button is on, or null when there is none.</summary>
    internal static int? PageAfter(PdfFormButtonStep step, int from, int pageCount)
    {
        int? page = step.Kind switch
        {
            PdfFormButtonStepKind.GoToPage => step.PageIndex,
            PdfFormButtonStepKind.NextPage => from + 1,
            PdfFormButtonStepKind.PreviousPage => from - 1,
            PdfFormButtonStepKind.FirstPage => 0,
            PdfFormButtonStepKind.LastPage => pageCount - 1,
            _ => null
        };
        return page >= 0 && page < pageCount ? page : null;
    }

    /// <summary>Gives the named fields the values they have in another set, or none where that has none.</summary>
    internal static void Put<T>(IDictionary<string, T> values, IReadOnlyDictionary<string, T> from, IEnumerable<string> names)
    {
        foreach (string name in names)
            if (from.TryGetValue(name, out T? value)) values[name] = value;
            else values.Remove(name);
    }
}
