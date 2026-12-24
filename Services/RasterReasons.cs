using KillerPdf.Engine.Documents;

namespace KillerPDF.Services;

/// <summary>
/// What keeps a page from being redacted or cleared in place, in words. The engine gives codes; the windows, the
/// phone and the command line all say them from here (issue 576).
/// </summary>
internal static class RasterReasons
{
    // In the order they're listed. "The area" stands for a redaction mark and for the Stamp window's area.
    internal static IReadOnlyDictionary<string, string> English { get; } = new Dictionary<string, string>
    {
        ["Str_RasterWhy_Picture"] = "A picture reaches past the area and can't be changed in place.",
        ["Str_RasterWhy_Gradient"] = "A gradient reaches past the area and can't be cut.",
        ["Str_RasterWhy_Drawing"] = "A drawing reaches past the area and can't be cut.",
        ["Str_RasterWhy_Transparency"] = "A transparency effect lies over the area.",
        ["Str_RasterWhy_Text"] = "KillerPDF can't read some of the page's text, so it can't tell whether that text is in the area.",
        ["Str_RasterWhy_Shared"] = "The page holds a hidden copy of something in the area, which can be on another page.",
        ["Str_RasterWhy_Page"] = "The page is built in a way KillerPDF can't take apart.",
    };

    private static readonly Dictionary<string, string> KeyOf = new(StringComparer.Ordinal)
    {
        ["Image"] = "Str_RasterWhy_Picture",
        ["Shading"] = "Str_RasterWhy_Gradient",
        ["Vector"] = "Str_RasterWhy_Drawing",
        ["SoftMask"] = "Str_RasterWhy_Transparency",
        ["UnreadableFont"] = "Str_RasterWhy_Text",
        ["UndecodableText"] = "Str_RasterWhy_Text",
        ["ZeroSizeText"] = "Str_RasterWhy_Text",
        ["SharedContent"] = "Str_RasterWhy_Shared",
        ["FormNesting"] = "Str_RasterWhy_Page",
        ["MarkedContentResource"] = "Str_RasterWhy_Page",
    };

    internal static bool Knows(string code) => KeyOf.ContainsKey(code);

    /// <summary>The pages of a plan that can only be done as an image, with what the engine found on them.</summary>
    internal static IReadOnlyList<PdfRedactionPageAnalysis> Pages(PdfContentRedactionPlan plan) =>
        [.. plan.Pages.Where(page => page.Method == PdfRedactionPageMethod.Raster)];

    /// <summary>The text keys of what is in the way on these pages, each once.</summary>
    internal static IReadOnlyList<string> Keys(IEnumerable<PdfRedactionPageAnalysis> pages)
    {
        HashSet<string> found = [.. pages.SelectMany(page => page.RasterReasons)
            .Select(code => KeyOf.GetValueOrDefault(code, "Str_RasterWhy_Page"))];
        return [.. English.Keys.Where(found.Contains)];
    }

    /// <summary>One sentence, or a list when there is more than one thing in the way.</summary>
    internal static string Lines(IEnumerable<PdfRedactionPageAnalysis> pages, Func<string, string> loc)
    {
        IReadOnlyList<string> keys = Keys(pages);
        return keys.Count == 1 ? loc(keys[0]) : string.Join("\n", keys.Select(key => "• " + loc(key)));
    }

    /// <summary>For the command line: a line for each page.</summary>
    internal static string EnglishLines(IEnumerable<PdfRedactionPageAnalysis> pages) =>
        string.Join(Environment.NewLine, pages.OrderBy(page => page.PageIndex)
            .Select(page => $"  Page {page.PageIndex + 1}: {string.Join(" ", Keys([page]).Select(key => English[key]))}"));
}
