using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Editing;
using KillerPdf.Engine.Fonts;
using KillerPdf.Engine.Objects;

namespace KillerPdf.Engine.Documents;

/// <summary>Writes clickable table-of-contents pages from a bookmark plan.</summary>
public static class PdfTableOfContentsWriter
{
    /// <summary>Inserts table-of-contents pages at the beginning of a document.</summary>
    public static PdfTableOfContentsWriteResult Write(
        PdfDocument document, PdfTableOfContentsWriteOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        options ??= new PdfTableOfContentsWriteOptions();
        options = WithPageSize(document, options);
        Validate(options);
        double pageWidth = options.PageWidth!.Value;
        double pageHeight = options.PageHeight!.Value;

        PdfTableOfContentsPlan plan = PdfTableOfContentsPlanner.Plan(
            document, options.MaximumDepth);
        int rowsPerPage = (int)Math.Floor(
            (pageHeight - options.TopMargin - options.BottomMargin
             - options.TitleFontSize - options.TitleGap) / options.RowHeight);
        if (rowsPerPage < 1)
            throw new ArgumentException("The page layout has no room for table-of-contents rows.",
                nameof(options));
        int pageCount = Math.Max(1, (plan.Entries.Count + rowsPerPage - 1) / rowsPerPage);
        var pageEditor = new PdfIncrementalPageEditor(document);
        var links = new List<LinkPlacement>();
        // A document's own page labels stay with their pages. Without any, pages are counted from the
        // front, so every one after the contents moves up by the pages inserted here.
        PdfDictionary catalog = PdfPageTree.Read(document).Catalog;
        bool labeled = catalog.ContainsKey(new PdfName("PageLabels"u8));
        // A tagged document gets tagged contents pages, whose fonts are embedded as its rules ask.
        bool tagged = catalog.ContainsKey(new PdfName("StructTreeRoot"u8));
        var rows = new List<PdfTableOfContentsRow>();
        if (tagged) pageEditor.AllowUntaggedPageImports();

        for (int tocPageIndex = 0; tocPageIndex < pageCount; tocPageIndex++)
        {
            var content = new PdfContentStreamBuilder { StructureComesLater = tagged };
            int marked = 0;
            double titleBaseline = pageHeight - options.TopMargin - options.TitleFontSize;
            if (tagged)
            {
                // The heading is said once. On the pages after the first it only repeats.
                BeginText(content, options.LeftMargin, titleBaseline, options.TitleFontSize, PdfBookmarkStyle.Bold, null);
                if (tocPageIndex == 0) content.BeginMarkedContent(PdfStructureType.Paragraph, marked++);
                else content.BeginArtifact();
                ShowText(content, EmbeddedFont(PdfBookmarkStyle.Bold), options.Title);
                content.EndMarkedContent().EndText();
            }
            else if (IsLatin1(options.Title))
                DrawText(content, options.Title, options.LeftMargin, titleBaseline,
                    options.TitleFontSize, PdfStandardFont.HelveticaBold, null);
            else
            {
                BeginText(content, options.LeftMargin, titleBaseline, options.TitleFontSize, PdfBookmarkStyle.Bold, null);
                ShowText(content, EmbeddedFont(PdfBookmarkStyle.Bold), options.Title);
                content.EndText();
            }
            int first = tocPageIndex * rowsPerPage;
            int last = Math.Min(plan.Entries.Count, first + rowsPerPage);
            for (int entryIndex = first; entryIndex < last; entryIndex++)
            {
                PdfTableOfContentsEntry entry = plan.Entries[entryIndex];
                int row = entryIndex - first;
                double baseline = pageHeight - options.TopMargin
                    - options.TitleFontSize - options.TitleGap
                    - row * options.RowHeight - options.EntryFontSize;
                double left = options.LeftMargin + entry.Depth * options.IndentWidth;
                string label = labeled || entry.PageIndex is not { } target
                    ? entry.PageLabel ?? string.Empty
                    : (target + pageCount + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                // Fonts have no shape for a tab, and few have one for the wide spaces.
                string title = string.Concat(entry.Title.Select(character =>
                    char.IsWhiteSpace(character) || char.IsControl(character) ? ' ' : character));
                int leaderCount = Math.Max(2, (int)((pageWidth
                    - options.RightMargin - left) / (options.EntryFontSize * 0.52))
                    - title.Length - label.Length - 2);
                if (tagged)
                {
                    TrueTypeFont font = EmbeddedFont(entry.Style);
                    var ids = new List<int> { marked };
                    BeginText(content, left, baseline, options.EntryFontSize, entry.Style, entry.Color);
                    PdfStructureType type = entry.PageIndex.HasValue ? PdfStructureType.Link : PdfStructureType.Paragraph;
                    content.BeginMarkedContent(type, marked++);
                    bool complete = ShowText(content, font, title);
                    content.EndMarkedContent().BeginArtifact()
                        .ShowUnicodeText(" " + new string('.', leaderCount) + " ").EndMarkedContent();
                    if (label.Length > 0)
                    {
                        ids.Add(marked);
                        content.BeginMarkedContent(type, marked++);
                        complete &= ShowText(content, font, label);
                        content.EndMarkedContent();
                    }
                    content.EndText();
                    rows.Add(new PdfTableOfContentsRow(tocPageIndex, entry.Depth, ids,
                        complete ? null : (title + " " + label).TrimEnd(),
                        left, baseline - options.EntryFontSize * 0.2, pageWidth - options.RightMargin - left,
                        options.RowHeight, entry.PageIndex + pageCount, entry.Destination, entry.Title));
                    continue;
                }
                string leader = " " + new string('.', leaderCount) + (label.Length == 0 ? string.Empty : " ");
                if (IsLatin1(title) && IsLatin1(label))
                    DrawText(content, title + leader + label, left, baseline, options.EntryFontSize,
                        Font(entry.Style), entry.Color);
                else
                {
                    // In parts, so a title read from right to left keeps its page number at the end of the line.
                    TrueTypeFont font = EmbeddedFont(entry.Style);
                    BeginText(content, left, baseline, options.EntryFontSize, entry.Style, entry.Color);
                    ShowText(content, font, title);
                    content.ShowUnicodeText(leader);
                    if (label.Length > 0) ShowText(content, font, label);
                    content.EndText();
                }
                if (entry.PageIndex.HasValue)
                    links.Add(new LinkPlacement(tocPageIndex, left,
                        baseline - options.EntryFontSize * 0.2,
                        pageWidth - options.RightMargin - left,
                        options.RowHeight, entry.PageIndex.Value + pageCount,
                        entry.Destination, entry.Title));
            }
            pageEditor.InsertPage(tocPageIndex, pageWidth, pageHeight, content);
        }

        byte[] pages = pageEditor.Build();
        if (tagged)
            return new PdfTableOfContentsWriteResult(PdfTableOfContentsStructure.Add(pages, pageCount, rows),
                pageCount, plan.Entries.Count, plan.UnresolvedCount);
        if (links.Count == 0)
            return new PdfTableOfContentsWriteResult(pages, pageCount,
                plan.Entries.Count, plan.UnresolvedCount);
        var annotations = new PdfIncrementalAnnotationEditor(PdfDocument.Open(pages));
        foreach (LinkPlacement link in links)
            annotations.AddPageLink(link.PageIndex, link.X, link.Y, link.Width,
                link.Height, link.DestinationPageIndex, destination: link.Destination,
                contents: link.Description);
        return new PdfTableOfContentsWriteResult(annotations.Build(), pageCount,
            plan.Entries.Count, plan.UnresolvedCount);
    }

    private static void DrawText(PdfContentStreamBuilder content, string text,
        double x, double y, double size, PdfStandardFont font, PdfRgbColor? color)
    {
        PdfRgbColor value = color ?? new PdfRgbColor(0, 0, 0);
        content.SetFillRgb(value.Red, value.Green, value.Blue)
            .BeginText().SetFont(font, size).MoveText(x, y)
            .ShowLatin1Text(text).EndText();
    }

    private static void BeginText(PdfContentStreamBuilder content,
        double x, double y, double size, PdfBookmarkStyle style, PdfRgbColor? color)
    {
        PdfRgbColor value = color ?? new PdfRgbColor(0, 0, 0);
        content.SetFillRgb(value.Red, value.Green, value.Blue)
            .BeginText().SetFont(EmbeddedFont(style), size).MoveText(x, y);
    }

    // Draws a question mark for a character the font has no shape for, and says so by returning false.
    private static bool ShowText(PdfContentStreamBuilder content, TrueTypeFont font, string text)
    {
        IReadOnlyList<FontGlyphMapping> glyphs = font.MapVisualText(text);
        if (!PdfBidiText.HasRightToLeft(text) && glyphs.All(glyph => glyph.Glyph != 0))
        {
            content.ShowUnicodeText(text);
            return true;
        }
        ushort missing = font.MapText("?")[0].Glyph;
        foreach (FontGlyphMapping glyph in glyphs)
            if (glyph.Glyph != 0) content.ShowGlyph(glyph.Glyph, glyph.UnicodeSequence);
            else content.ShowGlyph(missing, "?");
        return glyphs.All(glyph => glyph.Glyph != 0);
    }

    private static TrueTypeFont EmbeddedFont(PdfBookmarkStyle style) => PdfStandardFontSubstitutes.Find(Font(style) switch
    {
        PdfStandardFont.HelveticaBoldOblique => "Helvetica-BoldOblique",
        PdfStandardFont.HelveticaBold => "Helvetica-Bold",
        PdfStandardFont.HelveticaOblique => "Helvetica-Oblique",
        _ => "Helvetica"
    });

    private static PdfStandardFont Font(PdfBookmarkStyle style) => style switch
    {
        PdfBookmarkStyle.Bold | PdfBookmarkStyle.Italic => PdfStandardFont.HelveticaBoldOblique,
        PdfBookmarkStyle.Bold => PdfStandardFont.HelveticaBold,
        PdfBookmarkStyle.Italic => PdfStandardFont.HelveticaOblique,
        _ => PdfStandardFont.Helvetica
    };

    // The built-in font has these letters and no others. Anything else needs the embedded one.
    private static bool IsLatin1(string value) => value.All(character => character <= 0xff);

    // #512: with no explicit size the contents pages match the first page as it displays (crop box, physical
    // points, /Rotate applied), so an A4 or A6 document no longer gets Letter contents. A page too small for the
    // margins and one row falls back to Letter rather than failing the whole command.
    private static PdfTableOfContentsWriteOptions WithPageSize(
        PdfDocument document, PdfTableOfContentsWriteOptions options)
    {
        if (options.PageWidth.HasValue && options.PageHeight.HasValue) return options;
        const double LetterWidth = 612, LetterHeight = 792;
        double width = LetterWidth, height = LetterHeight;
        IReadOnlyList<PdfPageInformation> pages = PdfPageInformation.Read(document);
        if (pages.Count > 0)
        {
            PdfPageInformation first = pages[0];
            bool sideways = first.Rotation is 90 or 270;
            double w = sideways ? first.PhysicalHeight : first.PhysicalWidth;
            double h = sideways ? first.PhysicalWidth : first.PhysicalHeight;
            bool fits = double.IsFinite(w) && double.IsFinite(h)
                && options.LeftMargin + options.RightMargin < (options.PageWidth ?? w)
                && (options.PageHeight ?? h) - options.TopMargin - options.BottomMargin
                   - options.TitleFontSize - options.TitleGap >= options.RowHeight;
            if (fits) { width = w; height = h; }
        }
        return options with { PageWidth = options.PageWidth ?? width, PageHeight = options.PageHeight ?? height };
    }

    private static void Validate(PdfTableOfContentsWriteOptions options)
    {
        if (options.MaximumDepth is < 1 or > 256)
            throw new ArgumentOutOfRangeException(nameof(options));
        Positive(options.PageWidth!.Value, nameof(options.PageWidth));
        Positive(options.PageHeight!.Value, nameof(options.PageHeight));
        Positive(options.LeftMargin, nameof(options.LeftMargin));
        Positive(options.RightMargin, nameof(options.RightMargin));
        Positive(options.TopMargin, nameof(options.TopMargin));
        Positive(options.BottomMargin, nameof(options.BottomMargin));
        Positive(options.TitleFontSize, nameof(options.TitleFontSize));
        Positive(options.EntryFontSize, nameof(options.EntryFontSize));
        Positive(options.RowHeight, nameof(options.RowHeight));
        Positive(options.TitleGap, nameof(options.TitleGap));
        Positive(options.IndentWidth, nameof(options.IndentWidth));
        if (options.LeftMargin + options.RightMargin >= options.PageWidth!.Value)
            throw new ArgumentException("The horizontal margins consume the page width.", nameof(options));
        if (string.IsNullOrWhiteSpace(options.Title))
            throw new ArgumentException("The table-of-contents title cannot be empty.", nameof(options));
    }

    private static void Positive(double value, string name)
    {
        if (!double.IsFinite(value) || value <= 0)
            throw new ArgumentOutOfRangeException(name);
    }

    private sealed record LinkPlacement(int PageIndex, double X, double Y,
        double Width, double Height, int DestinationPageIndex,
        PdfDestination? Destination, string Description);
}

/// <summary>Controls clickable table-of-contents page generation.</summary>
public sealed record PdfTableOfContentsWriteOptions
{
    /// <summary>Gets the generated heading.</summary>
    public string Title { get; init; } = "Table of Contents";
    /// <summary>Gets the maximum bookmark hierarchy depth.</summary>
    public int MaximumDepth { get; init; } = 6;
    /// <summary>Gets the generated page width in points, or null to match the document's first page.</summary>
    public double? PageWidth { get; init; }
    /// <summary>Gets the generated page height in points, or null to match the document's first page.</summary>
    public double? PageHeight { get; init; }
    /// <summary>Gets the left page margin in points.</summary>
    public double LeftMargin { get; init; } = 54;
    /// <summary>Gets the right page margin in points.</summary>
    public double RightMargin { get; init; } = 54;
    /// <summary>Gets the top page margin in points.</summary>
    public double TopMargin { get; init; } = 54;
    /// <summary>Gets the bottom page margin in points.</summary>
    public double BottomMargin { get; init; } = 54;
    /// <summary>Gets the heading font size.</summary>
    public double TitleFontSize { get; init; } = 18;
    /// <summary>Gets the entry font size.</summary>
    public double EntryFontSize { get; init; } = 11;
    /// <summary>Gets the distance between entry baselines.</summary>
    public double RowHeight { get; init; } = 16;
    /// <summary>Gets the distance after the heading.</summary>
    public double TitleGap { get; init; } = 22;
    /// <summary>Gets the indentation applied per hierarchy level.</summary>
    public double IndentWidth { get; init; } = 18;
}

/// <summary>Reports the generated document and table-of-contents coverage.</summary>
public sealed record PdfTableOfContentsWriteResult(
    byte[] Document, int InsertedPageCount, int EntryCount, int UnresolvedCount);
