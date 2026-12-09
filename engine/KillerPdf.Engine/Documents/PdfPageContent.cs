using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Objects;
using KillerPdf.Engine.Parsing;

namespace KillerPdf.Engine.Documents;

/// <summary>An axis-aligned rectangle in PDF points.</summary>
public readonly record struct PdfContentBounds(double Left, double Bottom, double Right, double Top)
{
    /// <summary>Gets the rectangle width.</summary>
    public double Width => Right - Left;
    /// <summary>Gets the rectangle height.</summary>
    public double Height => Top - Bottom;
    internal static PdfContentBounds Union(IEnumerable<PdfContentBounds> boxes)
    {
        var items = boxes.ToArray();
        return items.Length == 0 ? default : new(items.Min(b => b.Left), items.Min(b => b.Bottom),
            items.Max(b => b.Right), items.Max(b => b.Top));
    }
}

/// <summary>Decoded text and its font and page geometry.</summary>
public sealed record PdfExtractedLetter(string Value, PdfContentBounds BoundingBox,
    string FontName, double FontSize, double PointSize, PdfPoint StartBaseLine, PdfPoint EndBaseLine)
{
    /// <summary>Gets the glyph bounds in PDF points.</summary>
    public PdfContentBounds GlyphRectangle => BoundingBox;
    /// <summary>Gets the marked-content identifier that tags this character, when it has one.</summary>
    public int? MarkedContentId { get; init; }
    /// <summary>Gets the unit vector along the turned baseline, used when the glyph has no advance.</summary>
    public PdfPoint BaselineDirection { get; init; }
    /// <summary>Gets the dominant direction of the transformed text advance, or of the turned
    /// baseline when the glyph has no advance width.</summary>
    public PdfWritingDirection WritingDirection
    {
        get
        {
            var (dx, dy) = AdvanceVector;
            return Math.Abs(dx) >= Math.Abs(dy)
                ? dx >= 0 ? PdfWritingDirection.LeftToRight : PdfWritingDirection.RightToLeft
                : dy >= 0 ? PdfWritingDirection.BottomToTop : PdfWritingDirection.TopToBottom;
        }
    }

    /// <summary>The advance, or the baseline direction for a zero-width glyph (#560).</summary>
    internal (double X, double Y) AdvanceVector
    {
        get
        {
            double dx = EndBaseLine.X - StartBaseLine.X;
            double dy = EndBaseLine.Y - StartBaseLine.Y;
            return Math.Sqrt(dx * dx + dy * dy) > 0.001 || BaselineDirection == default
                ? (dx, dy) : (BaselineDirection.X, BaselineDirection.Y);
        }
    }
}

/// <summary>The dominant direction of a transformed text advance.</summary>
public enum PdfWritingDirection
{
    /// <summary>Text advances toward increasing X coordinates.</summary>
    LeftToRight,
    /// <summary>Text advances toward decreasing X coordinates.</summary>
    RightToLeft,
    /// <summary>Text advances toward decreasing Y coordinates.</summary>
    TopToBottom,
    /// <summary>Text advances toward increasing Y coordinates.</summary>
    BottomToTop
}

/// <summary>A geometrically contiguous word.</summary>
public sealed class PdfExtractedWord
{
    internal PdfExtractedWord(IEnumerable<PdfExtractedLetter> letters)
    {
        PdfExtractedLetter[] drawn = letters.ToArray();
        IReadOnlyList<PdfExtractedLetter> reading = PdfReadingOrder.Letters(drawn);
        DrawnLetters = Array.AsReadOnly(drawn);
        // Most words are already in reading order, so they share one list.
        Letters = ReferenceEquals(reading, drawn) ? DrawnLetters : Array.AsReadOnly(reading.ToArray());
        Text = string.Concat(Letters.Select(l => l.Value));
        BoundingBox = PdfContentBounds.Union(Letters.Select(l => l.BoundingBox));
    }
    /// <summary>Gets the word text in reading order.</summary>
    public string Text { get; }
    /// <summary>Gets the word bounds.</summary>
    public PdfContentBounds BoundingBox { get; }
    /// <summary>Gets the constituent characters in reading order, which is content order except for
    /// right-to-left text drawn left to right.</summary>
    public IReadOnlyList<PdfExtractedLetter> Letters { get; }
    /// <summary>Gets the constituent characters in content order, the order their glyphs were drawn.
    /// The first and last of these are the ends of the word's baseline; for right-to-left text drawn
    /// left to right they are the reverse of <see cref="Letters"/>.</summary>
    public IReadOnlyList<PdfExtractedLetter> DrawnLetters { get; }
}

/// <summary>An image placement in PDF coordinates.</summary>
public sealed record PdfExtractedImage(
    PdfContentBounds BoundingBox,
    string? ResourceName = null,
    bool IsInline = false,
    int PixelWidth = 0,
    int PixelHeight = 0,
    double RenderedWidth = 0,
    double RenderedHeight = 0)
{
    /// <summary>Gets the image stream drawn, when it is an XObject.</summary>
    internal PdfStream? Source { get; init; }
    /// <summary>Gets the matrix that maps the image's unit square onto the page.</summary>
    internal PdfTextContentReader.Matrix? Placement { get; init; }
    internal PdfDictionary? Resources { get; init; }

    /// <summary>Gets the effective horizontal resolution in dots per inch.</summary>
    public double? HorizontalDpi => PixelWidth > 0 && RenderedWidth > 0
        ? PixelWidth * 72d / RenderedWidth : null;

    /// <summary>Gets the effective vertical resolution in dots per inch.</summary>
    public double? VerticalDpi => PixelHeight > 0 && RenderedHeight > 0
        ? PixelHeight * 72d / RenderedHeight : null;
}

/// <summary>One geometry-building operator in an extracted vector path.</summary>
public sealed record PdfExtractedPathSegment(string Operator, IReadOnlyList<PdfPoint> Points);

/// <summary>A vector path and the operator that paints, clips, or discards it.</summary>
public sealed record PdfExtractedPath(
    IReadOnlyList<PdfExtractedPathSegment> Segments,
    PdfContentBounds BoundingBox,
    string PaintOperator,
    bool IsClippingPath);

/// <summary>A shading paint operation and its active page-space bounds.</summary>
public sealed record PdfExtractedShading(
    string ResourceName,
    int ShadingType,
    PdfContentBounds BoundingBox);

/// <summary>One balanced marked-content sequence in interpreted instruction order.</summary>
public sealed record PdfExtractedMarkedContent(
    string Tag,
    int StartInstructionIndex,
    int EndInstructionIndex,
    int Depth,
    string? PropertyName,
    int? MarkedContentId,
    string? ActualText)
{
    /// <summary>Gets whether the sequence is explicitly marked as an artifact.</summary>
    public bool IsArtifact => Tag == "Artifact";
    /// <summary>Gets whether the sequence selects optional content.</summary>
    public bool IsOptionalContent => Tag == "OC";
}

internal static class PdfTextJoin
{
    /// <summary>
    /// Joins letters into text, adding a space where the gap between two glyphs on the
    /// baseline is a word gap. TeX and table cells often separate words by position only,
    /// with no space glyph. Uses the same threshold as the word grouping.
    /// </summary>
    internal static string Join(IEnumerable<PdfExtractedLetter> letters)
    {
        var text = new System.Text.StringBuilder();
        PdfExtractedLetter? previous = null;
        foreach (var letter in letters)
        {
            if (previous is not null && IsWordGap(previous, letter)) text.Append(' ');
            text.Append(letter.Value);
            previous = letter;
        }
        return text.ToString();
    }

    /// <summary>Whether a word gap separates the end of one run from the start of the next.</summary>
    internal static bool IsWordGap(PdfExtractedTextRun previous, PdfExtractedTextRun next) =>
        IsWordGap(previous.Letters[^1], next.Letters[0]);

    private static bool IsWordGap(PdfExtractedLetter previous, PdfExtractedLetter letter)
    {
        if (string.IsNullOrWhiteSpace(previous.Value) || string.IsNullOrWhiteSpace(letter.Value)) return false;
        double dx = previous.EndBaseLine.X - previous.StartBaseLine.X;
        double dy = previous.EndBaseLine.Y - previous.StartBaseLine.Y;
        double length = Math.Sqrt(dx * dx + dy * dy);
        double ux = length > 0.001 ? dx / length : 1, uy = length > 0.001 ? dy / length : 0;
        double gapX = letter.StartBaseLine.X - previous.EndBaseLine.X;
        double gapY = letter.StartBaseLine.Y - previous.EndBaseLine.Y;
        double gap = gapX * ux + gapY * uy;
        double across = Math.Abs(gapY * ux - gapX * uy);
        double em = Math.Max(1, Math.Min(previous.PointSize, letter.PointSize));
        return across <= em * 0.35 && gap > em * 0.22;
    }
}

/// <summary>A contiguous sequence of extracted characters sharing font and writing direction.</summary>
public sealed class PdfExtractedTextRun
{
    internal PdfExtractedTextRun(IEnumerable<PdfExtractedLetter> letters)
    {
        Letters = Array.AsReadOnly(letters.ToArray());
        Text = PdfTextJoin.Join(Letters);
        BoundingBox = PdfContentBounds.Union(Letters.Select(letter => letter.BoundingBox));
        FontName = Letters[0].FontName;
        FontSize = Letters[0].FontSize;
        PointSize = Letters.Max(letter => letter.PointSize);
        WritingDirection = Letters[0].WritingDirection;
    }

    /// <summary>Gets the run text in content order.</summary>
    public string Text { get; }
    /// <summary>Gets the run bounds in PDF points.</summary>
    public PdfContentBounds BoundingBox { get; }
    /// <summary>Gets the source font face name.</summary>
    public string FontName { get; }
    /// <summary>Gets the source text-state font size.</summary>
    public double FontSize { get; }
    /// <summary>Gets the largest effective character size in the run.</summary>
    public double PointSize { get; }
    /// <summary>Gets the run's dominant writing direction.</summary>
    public PdfWritingDirection WritingDirection { get; }
    /// <summary>Gets the run's characters in content order.</summary>
    public IReadOnlyList<PdfExtractedLetter> Letters { get; }
}

/// <summary>Text runs that occupy the same visual baseline.</summary>
public sealed class PdfExtractedLine
{
    internal PdfExtractedLine(IEnumerable<PdfExtractedTextRun> runs)
    {
        Runs = Array.AsReadOnly(runs.ToArray());
        RunTexts = Array.AsReadOnly(Runs.Select((run, index) =>
            index > 0 && PdfTextJoin.IsWordGap(Runs[index - 1], run) ? " " + run.Text : run.Text).ToArray());
        Text = PdfReadingOrder.Line(string.Concat(RunTexts), Runs);
        BoundingBox = PdfContentBounds.Union(Runs.Select(run => run.BoundingBox));
        WritingDirection = Runs[0].WritingDirection;
    }

    /// <summary>Gets the line text in reading order.</summary>
    public string Text { get; }
    /// <summary>Gets the line bounds in PDF points.</summary>
    public PdfContentBounds BoundingBox { get; }
    /// <summary>Gets the line's dominant writing direction.</summary>
    public PdfWritingDirection WritingDirection { get; }
    /// <summary>Gets the line's text runs in content order.</summary>
    public IReadOnlyList<PdfExtractedTextRun> Runs { get; }
    /// <summary>Each run's text with the word space that comes before it on the line.</summary>
    internal IReadOnlyList<string> RunTexts { get; }
}

/// <summary>Text and image geometry extracted from an unrotated page.</summary>
public sealed class PdfPageContent
{
    internal PdfPageContent(double width, double height, IEnumerable<PdfExtractedLetter> letters,
        IEnumerable<PdfExtractedImage> images, IEnumerable<PdfContentInstruction> instructions,
        IEnumerable<PdfExtractedPath> paths,
        IEnumerable<PdfExtractedShading> shadings,
        IEnumerable<string>? diagnostics = null)
    {
        Width = width;
        Height = height;
        Letters = Array.AsReadOnly(letters.ToArray());
        Images = Array.AsReadOnly(images.ToArray());
        Instructions = Array.AsReadOnly(instructions.ToArray());
        Paths = Array.AsReadOnly(paths.ToArray());
        Shadings = Array.AsReadOnly(shadings.ToArray());
        MarkedContent = ReadMarkedContent(Instructions);
        Diagnostics = Array.AsReadOnly((diagnostics ?? []).ToArray());
        Words = GroupWords(Letters);
        TextRuns = GroupTextRuns(Letters);
        Lines = GroupLines(TextRuns);
        Text = string.Join(" ", Words.Select(w => w.Text));
    }
    /// <summary>Gets the page width in points.</summary>
    public double Width { get; }
    /// <summary>Gets the page height in points.</summary>
    public double Height { get; }
    /// <summary>Gets the physical scale of default user-space coordinates, in 1/72-inch points.</summary>
    public double UserUnit { get; init; } = 1;
    /// <summary>Gets all decoded characters.</summary>
    public IReadOnlyList<PdfExtractedLetter> Letters { get; }
    /// <summary>Gets geometrically grouped words.</summary>
    public IReadOnlyList<PdfExtractedWord> Words { get; }
    /// <summary>Gets contiguous text runs with shared font and writing direction.</summary>
    public IReadOnlyList<PdfExtractedTextRun> TextRuns { get; }
    /// <summary>Gets text runs grouped by visual baseline.</summary>
    public IReadOnlyList<PdfExtractedLine> Lines { get; }
    /// <summary>Gets image placements.</summary>
    public IReadOnlyList<PdfExtractedImage> Images { get; }
    /// <summary>Gets the interpreted page instructions, including expanded Form XObjects.</summary>
    public IReadOnlyList<PdfContentInstruction> Instructions { get; }
    /// <summary>Gets vector paths in interpreted painting order.</summary>
    public IReadOnlyList<PdfExtractedPath> Paths { get; }
    /// <summary>Gets shading paint operations in interpreted painting order.</summary>
    public IReadOnlyList<PdfExtractedShading> Shadings { get; }
    /// <summary>Gets balanced marked-content and optional-content sequences.</summary>
    public IReadOnlyList<PdfExtractedMarkedContent> MarkedContent { get; }
    /// <summary>Gets compatibility recoveries encountered while extracting this page.</summary>
    public IReadOnlyList<string> Diagnostics { get; }
    /// <summary>Gets words separated by spaces in content order.</summary>
    public string Text { get; }
    /// <summary>Enumerates extracted words.</summary>
    public IEnumerable<PdfExtractedWord> GetWords() => Words;
    /// <summary>Enumerates image placements.</summary>
    public IEnumerable<PdfExtractedImage> GetImages() => Images;

    private static System.Collections.ObjectModel.ReadOnlyCollection<PdfExtractedMarkedContent> ReadMarkedContent(
        IReadOnlyList<PdfContentInstruction> instructions)
    {
        var stack = new Stack<(string Tag, int Start, int Depth, string? Property,
            int? Mcid, string? ActualText)>();
        var result = new List<PdfExtractedMarkedContent>();
        for (int index = 0; index < instructions.Count; index++)
        {
            PdfContentInstruction instruction = instructions[index];
            if (instruction.Operator is "BMC" or "BDC")
            {
                if (instruction.Operands.Count < 1 || instruction.Operands[0] is not PdfName tag)
                    throw new FormatException("A marked-content sequence has no valid tag.");
                string? propertyName = instruction.Operator == "BDC"
                    && instruction.Operands.Count == 2 && instruction.Operands[1] is PdfName property
                    ? property.ValueAsLatin1() : null;
                PdfDictionary? properties = instruction.Operator == "BDC"
                    && instruction.Operands.Count == 2
                    ? instruction.Operands[1] as PdfDictionary : null;
                int? mcid = properties is not null
                    && properties.TryGetValue(new PdfName("MCID"u8), out PdfObject? id)
                    && id is PdfInteger integer && integer.Value is >= 0 and <= int.MaxValue
                    ? (int)integer.Value : null;
                string? actualText = properties is not null
                    && properties.TryGetValue(new PdfName("ActualText"u8), out PdfObject? replacement)
                    && replacement is PdfString text
                    ? PdfUnicodeEncoding.DecodeTextString(text.Bytes.Span,
                        "A marked-content /ActualText value") : null;
                stack.Push((tag.ValueAsLatin1(), index, stack.Count, propertyName, mcid, actualText));
            }
            else if (instruction.Operator == "EMC")
            {
                if (!stack.TryPop(out var opening))
                    throw new FormatException("A marked-content sequence has an unmatched EMC operator.");
                result.Add(new PdfExtractedMarkedContent(opening.Tag, opening.Start, index,
                    opening.Depth, opening.Property, opening.Mcid, opening.ActualText));
            }
        }
        if (stack.Count > 0)
            throw new FormatException("A marked-content sequence is not closed.");
        return Array.AsReadOnly(result.OrderBy(item => item.StartInstructionIndex).ToArray());
    }

    private static List<PdfExtractedTextRun> GroupTextRuns(IReadOnlyList<PdfExtractedLetter> letters)
    {
        var runs = new List<PdfExtractedTextRun>();
        var current = new List<PdfExtractedLetter>();
        void Flush()
        {
            if (current.Count > 0) { runs.Add(new PdfExtractedTextRun(current)); current.Clear(); }
        }
        foreach (var letter in letters)
        {
            if (current.Count > 0)
            {
                var first = current[0];
                var previous = current[^1];
                bool sameFont = string.Equals(first.FontName, letter.FontName, StringComparison.Ordinal)
                    && Math.Abs(first.FontSize - letter.FontSize) <= 0.001;
                bool sameDirection = first.WritingDirection == letter.WritingDirection;
                if (!sameFont || !sameDirection || !SharesBaseline(previous, letter)) Flush();
            }
            current.Add(letter);
        }
        Flush();
        return runs;
    }

    private static List<PdfExtractedLine> GroupLines(IReadOnlyList<PdfExtractedTextRun> runs)
    {
        var lines = new List<PdfExtractedLine>();
        var current = new List<PdfExtractedTextRun>();
        void Flush()
        {
            if (current.Count > 0) { lines.Add(new PdfExtractedLine(current)); current.Clear(); }
        }
        foreach (var run in runs)
        {
            if (current.Count > 0)
            {
                var previous = current[^1];
                if (previous.WritingDirection != run.WritingDirection
                    || !SharesBaseline(previous.Letters[^1], run.Letters[0])) Flush();
            }
            current.Add(run);
        }
        Flush();
        return lines;
    }

    private static bool SharesBaseline(PdfExtractedLetter first, PdfExtractedLetter second)
    {
        var (dx, dy) = first.AdvanceVector;
        double length = Math.Sqrt(dx * dx + dy * dy);
        double ux = length > 0.001 ? dx / length : 1;
        double uy = length > 0.001 ? dy / length : 0;
        double offsetX = second.StartBaseLine.X - first.EndBaseLine.X;
        double offsetY = second.StartBaseLine.Y - first.EndBaseLine.Y;
        double across = Math.Abs(offsetY * ux - offsetX * uy);
        return across <= Math.Max(1, Math.Min(first.PointSize, second.PointSize) * 0.35);
    }

    private static List<PdfExtractedWord> GroupWords(IReadOnlyList<PdfExtractedLetter> letters)
    {
        var words = new List<PdfExtractedWord>();
        var current = new List<PdfExtractedLetter>();
        void Flush()
        {
            if (current.Count > 0) { words.Add(new PdfExtractedWord(current)); current.Clear(); }
        }
        foreach (var letter in letters)
        {
            if (string.IsNullOrWhiteSpace(letter.Value)) { Flush(); continue; }
            if (current.Count > 0)
            {
                var previous = current[^1];
                double length = Math.Sqrt(Math.Pow(previous.EndBaseLine.X - previous.StartBaseLine.X, 2)
                    + Math.Pow(previous.EndBaseLine.Y - previous.StartBaseLine.Y, 2));
                var (dx, dy) = previous.AdvanceVector;
                double unit = Math.Sqrt(dx * dx + dy * dy);
                double ux = unit > 0.001 ? dx / unit : 1, uy = unit > 0.001 ? dy / unit : 0;
                double gapX = letter.StartBaseLine.X - previous.EndBaseLine.X;
                double gapY = letter.StartBaseLine.Y - previous.EndBaseLine.Y;
                double gap = gapX * ux + gapY * uy;
                double across = Math.Abs(gapY * ux - gapX * uy);
                double em = Math.Max(1, Math.Min(previous.PointSize, letter.PointSize));
                if (across > em * 0.35 || gap > em * 0.22 || gap < -Math.Max(length, em * 0.5)) Flush();
            }
            current.Add(letter);
        }
        Flush();
        return PdfReadingOrder.Words(words);
    }
}
