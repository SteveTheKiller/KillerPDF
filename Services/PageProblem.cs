using System.IO;
using KillerPdf.Engine.Filters;

namespace KillerPDF.Services;

/// <summary>
/// What the footer and the page's tooltip say about a page that isn't shown whole. The engine describes what it
/// met in English and in PDF terms, so its sentences are for reports and the command line only.
/// </summary>
internal static class PageProblem
{
    /// <summary>For a page that shows, but not with everything in it.</summary>
    internal static string Incomplete(int page, Func<string, string> loc) =>
        string.Format(loc("Str_PageIncomplete"), page + 1);

    /// <summary>For a page that doesn't show at all. A failure that isn't the file's, such as a drive that went
    /// away, keeps its own message.</summary>
    internal static string CannotShow(Exception error, int page, Func<string, string> loc)
    {
        // Parallel rows fail together, all for the same reason.
        while (error is AggregateException { InnerExceptions.Count: > 0 } rows) error = rows.InnerExceptions[0];
        return error is FormatException or NotSupportedException or InvalidDataException or PdfFilterException
            ? string.Format(loc("Str_PageRenderError"), page + 1)
            : string.Format(loc("Str_RenderError"), error.Message);
    }
}
