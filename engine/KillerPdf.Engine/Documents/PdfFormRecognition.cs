using KillerPdf.Engine.Editing;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Fonts;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace KillerPdf.Engine.Documents;

/// <summary>A field type proposed by automatic form recognition.</summary>
public enum PdfRecognizedFieldKind
{
    /// <summary>A text field.</summary>
    Text,
    /// <summary>A checkbox.</summary>
    CheckBox,
    /// <summary>One option in a radio group.</summary>
    RadioButton,
    /// <summary>A fixed-choice dropdown.</summary>
    DropDown,
    /// <summary>An editable combo box.</summary>
    EditableComboBox,
    /// <summary>A list box.</summary>
    ListBox,
    /// <summary>A push button.</summary>
    PushButton,
    /// <summary>A barcode field.</summary>
    Barcode,
    /// <summary>A signature field.</summary>
    Signature
}

/// <summary>A safe action that may be assigned to a reviewed push-button proposal.</summary>
public enum PdfRecognizedPushButtonActionKind
{
    /// <summary>Opens an absolute URI.</summary>
    Uri,
    /// <summary>Navigates to a page.</summary>
    Page,
    /// <summary>Navigates to a named destination.</summary>
    NamedDestination,
    /// <summary>Resets all or selected fields.</summary>
    ResetForm,
    /// <summary>Submits PDF form data to an absolute URI.</summary>
    SubmitPdf
}

/// <summary>Describes a reviewed push-button action without executable script content.</summary>
public sealed record PdfRecognizedPushButtonAction
{
    /// <summary>Creates a validated reviewed action.</summary>
    public PdfRecognizedPushButtonAction(PdfRecognizedPushButtonActionKind kind,
        string? target = null, int? pageIndex = null,
        IEnumerable<string>? fields = null, bool excludeFields = false)
    {
        if (!Enum.IsDefined(kind)) throw new ArgumentOutOfRangeException(nameof(kind));
        string[]? selectedFields = fields?.ToArray();
        if (selectedFields?.Any(string.IsNullOrWhiteSpace) == true
            || selectedFields?.Distinct(StringComparer.Ordinal).Count() != selectedFields?.Length)
            throw new ArgumentException("Push-button field selections must be nonempty and unique.", nameof(fields));
        if (excludeFields && selectedFields is not { Length: > 0 })
            throw new ArgumentException("Excluded push-button fields must be specified.", nameof(fields));
        bool needsTarget = kind is PdfRecognizedPushButtonActionKind.Uri
            or PdfRecognizedPushButtonActionKind.NamedDestination
            or PdfRecognizedPushButtonActionKind.SubmitPdf;
        if (needsTarget != !string.IsNullOrWhiteSpace(target))
            throw new ArgumentException(needsTarget
                ? "This push-button action requires a target."
                : "This push-button action does not accept a target.", nameof(target));
        if ((kind == PdfRecognizedPushButtonActionKind.Page) != pageIndex.HasValue
            || pageIndex < 0)
            throw new ArgumentException(kind == PdfRecognizedPushButtonActionKind.Page
                ? "A page push-button action requires a nonnegative page index."
                : "Only a page push-button action accepts a page index.", nameof(pageIndex));
        if (selectedFields is not null
            && kind is not (PdfRecognizedPushButtonActionKind.ResetForm
                or PdfRecognizedPushButtonActionKind.SubmitPdf))
            throw new ArgumentException("Only reset and submit actions accept field selections.", nameof(fields));
        Kind = kind;
        Target = target;
        PageIndex = pageIndex;
        Fields = selectedFields is null ? null : Array.AsReadOnly(selectedFields);
        ExcludeFields = excludeFields;
    }

    /// <summary>Gets the reviewed action type.</summary>
    public PdfRecognizedPushButtonActionKind Kind { get; }
    /// <summary>Gets the URI or named destination target.</summary>
    public string? Target { get; }
    /// <summary>Gets the zero-based destination page index.</summary>
    public int? PageIndex { get; }
    /// <summary>Gets the selected reset or submit fields.</summary>
    public IReadOnlyList<string>? Fields { get; }
    /// <summary>Gets whether the field selection is excluded rather than included.</summary>
    public bool ExcludeFields { get; }
}

/// <summary>The review state of a recognized field proposal.</summary>
public enum PdfFormProposalStatus
{
    /// <summary>The proposal is awaiting review.</summary>
    Proposed,
    /// <summary>The proposal was accepted for authoring.</summary>
    Accepted,
    /// <summary>The proposal was rejected.</summary>
    Rejected
}

/// <summary>An edge or center used to align reviewed form proposals.</summary>
public enum PdfFormProposalAlignment
{
    /// <summary>Align left edges.</summary>
    Left,
    /// <summary>Align horizontal centers.</summary>
    HorizontalCenter,
    /// <summary>Align right edges.</summary>
    Right,
    /// <summary>Align bottom edges.</summary>
    Bottom,
    /// <summary>Align vertical centers.</summary>
    VerticalCenter,
    /// <summary>Align top edges.</summary>
    Top
}

/// <summary>A direction used to distribute reviewed form proposals evenly.</summary>
public enum PdfFormProposalDistribution
{
    /// <summary>Distribute equal horizontal gaps.</summary>
    Horizontal,
    /// <summary>Distribute equal vertical gaps.</summary>
    Vertical
}

/// <summary>Conservative geometry limits for digital-page field recognition.</summary>
public sealed record PdfFormRecognitionOptions
{
    /// <summary>Gets the smallest accepted rectangle dimension in points.</summary>
    public double MinimumDimension { get; init; } = 8;
    /// <summary>Gets the largest accepted field height in points.</summary>
    public double MaximumHeight { get; init; } = 60;
    /// <summary>Gets the largest square dimension proposed as a checkbox.</summary>
    public double MaximumCheckBoxDimension { get; init; } = 30;
    /// <summary>Gets the largest gap between a field and a proposed text label.</summary>
    public double MaximumLabelDistance { get; init; } = 72;
}

/// <summary>Finds conservative rectangular field candidates for explicit review.</summary>
public static class PdfFormRecognizer
{
    /// <summary>Returns pending proposals without modifying the source document.</summary>
    public static PdfFormRecognitionReview Recognize(
        PdfDocument document, PdfFormRecognitionOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        options ??= new PdfFormRecognitionOptions();
        if (!double.IsFinite(options.MinimumDimension)
            || options.MinimumDimension <= 0)
            throw new ArgumentOutOfRangeException(nameof(options));
        if (!double.IsFinite(options.MaximumHeight)
            || options.MaximumHeight < options.MinimumDimension)
            throw new ArgumentOutOfRangeException(nameof(options));
        if (!double.IsFinite(options.MaximumCheckBoxDimension)
            || options.MaximumCheckBoxDimension < options.MinimumDimension)
            throw new ArgumentOutOfRangeException(nameof(options));
        if (!double.IsFinite(options.MaximumLabelDistance)
            || options.MaximumLabelDistance <= 0)
            throw new ArgumentOutOfRangeException(nameof(options));
        var reader = new PdfPageContentReader(document);
        var proposals = new List<PdfFormFieldProposal>();
        IReadOnlyList<PdfPageInformation> pages = PdfPageInformation.Read(document);
        for (int pageIndex = 0; pageIndex < pages.Count; pageIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            PdfPageContent content = reader.Read(pageIndex, cancellationToken);
            PdfPageInformation crop = pages[pageIndex];
            PdfContentBounds[] widgets = [.. PdfFormWidgetReader.ReadPage(document, pageIndex)
                .Select(widget => new PdfContentBounds(
                    widget.Left, widget.Bottom, widget.Right, widget.Top))];
            var candidates = new List<(int PathIndex, PdfContentBounds Bounds, bool Square)>();
            foreach ((PdfExtractedPath path, int pathIndex) in content.Paths
                         .Select((path, index) => (path, index)))
            {
                if (path.IsClippingPath || !IsRectangle(path)
                    || path.PaintOperator is not ("S" or "s" or "B" or "B*"))
                    continue;
                PdfContentBounds bounds = path.BoundingBox;
                var absoluteBounds = Offset(bounds, crop);
                if (bounds.Width < options.MinimumDimension
                    || bounds.Height < options.MinimumDimension
                    || bounds.Height > options.MaximumHeight
                    || widgets.Any(widget => Intersects(widget, absoluteBounds)))
                    continue;
                bool square = Math.Max(bounds.Width, bounds.Height)
                    <= options.MaximumCheckBoxDimension
                    && Math.Abs(bounds.Width - bounds.Height)
                        <= Math.Max(bounds.Width, bounds.Height) * 0.2;
                candidates.Add((pathIndex, bounds, square));
            }

            // A row of touching, equally sized square cells is one character per box,
            // so it becomes a single comb text field rather than a checkbox per cell.
            var combs = new Dictionary<int, List<PdfContentBounds>>();
            var consumed = new HashSet<int>();
            // Cells share a row when their bottoms are within a point of the row's first cell, so a
            // row drawn at 100.45 and 100.55 is not split by rounding.
            var rows = new List<List<(int PathIndex, PdfContentBounds Bounds, bool Square)>>();
            foreach (var candidate in candidates.Where(candidate => candidate.Square)
                         .OrderBy(candidate => candidate.Bounds.Bottom)
                         .ThenBy(candidate => candidate.Bounds.Left))
                if (rows.Count > 0 && candidate.Bounds.Bottom - rows[^1][0].Bounds.Bottom <= 1) rows[^1].Add(candidate);
                else rows.Add([candidate]);
            foreach (var row in rows)
            {
                var run = new List<(int PathIndex, PdfContentBounds Bounds, bool Square)>();
                foreach (var cell in row.OrderBy(candidate => candidate.Bounds.Left)
                             .Append((-1, default, false)))
                {
                    if (cell.PathIndex >= 0 && run.Count > 0
                        && Near(cell.Bounds.Left, run[^1].Bounds.Right)
                        && Near(cell.Bounds.Height, run[^1].Bounds.Height)
                        && Near(cell.Bounds.Width, run[^1].Bounds.Width))
                    {
                        run.Add(cell);
                        continue;
                    }
                    // Two boxes side by side are usually a Yes/No pair of checkboxes, so a comb
                    // needs at least MinimumCombCells.
                    if (run.Count >= MinimumCombCells)
                    {
                        int first = run.Min(item => item.PathIndex);
                        combs[first] = [.. run.Select(item => item.Bounds)];
                        consumed.UnionWith(run.Select(item => item.PathIndex));
                    }
                    run = cell.PathIndex >= 0 ? [cell] : [];
                }
            }
            // A frame drawn around a comb row (same height, enclosing it) would otherwise overlap it
            // as a second field.
            PdfContentBounds[] combBounds = [.. combs.Values.Select(Union)];
            consumed.UnionWith(candidates
                .Where(candidate => !candidate.Square && combBounds.Any(comb =>
                    candidate.Bounds.Left <= comb.Left + 1 && candidate.Bounds.Right >= comb.Right - 1
                    && Near(candidate.Bounds.Bottom, comb.Bottom) && Near(candidate.Bounds.Top, comb.Top)))
                .Select(candidate => candidate.PathIndex));

            // What a label on a row can't reach past: every box found here, and the fields already on the page.
            PdfContentBounds[] boxes = [.. candidates.Select(candidate => candidate.Bounds)
                .Concat(widgets.Select(widget => new PdfContentBounds(widget.Left - crop.Left, widget.Bottom - crop.Bottom,
                    widget.Right - crop.Left, widget.Top - crop.Bottom)))];
            PdfContentBounds[] squares = [.. candidates
                .Where(candidate => candidate.Square && !consumed.Contains(candidate.PathIndex))
                .Select(candidate => candidate.Bounds)];

            int sequence = 0;
            foreach ((int pathIndex, PdfContentBounds bounds, bool square) in candidates)
            {
                if (combs.TryGetValue(pathIndex, out List<PdfContentBounds>? cells))
                {
                    PdfContentBounds comb = Union(cells);
                    sequence++;
                    string? combLabel = FindLabel(content, boxes, squares, comb, false,
                        options.MaximumLabelDistance);
                    proposals.Add(new PdfFormFieldProposal(
                        $"page-{pageIndex + 1}-path-{pathIndex + 1}", pageIndex, Offset(comb, crop),
                        PdfRecognizedFieldKind.Text, 0.8 + (combLabel is null ? 0 : 0.05),
                        combLabel is null
                            ? $"field_{pageIndex + 1}_{sequence}"
                            : NormalizeName(combLabel, pageIndex, sequence),
                        suggestedTooltip: combLabel, suggestedComb: true,
                        suggestedMaximumLength: cells.Count,
                        // The page draws the cells; a fill of its own would also hide a neighbour's
                        // line that runs on over it.
                        suggestedAppearanceStyle: ClearAppearance,
                        suggestedFontSize: Math.Min(12, Math.Floor(comb.Height * 0.75)),
                        coversPrintedText: CoversPrintedText(content.Lines, comb)));
                    continue;
                }
                if (consumed.Contains(pathIndex)) continue;
                var absoluteBounds = Offset(bounds, crop);
                sequence++;
                string? label = FindLabel(content, boxes, squares, bounds, square,
                    options.MaximumLabelDistance);
                string suggestedName = label is null
                    ? $"field_{pageIndex + 1}_{sequence}"
                    : NormalizeName(label, pageIndex, sequence);
                proposals.Add(new PdfFormFieldProposal(
                    $"page-{pageIndex + 1}-path-{pathIndex + 1}", pageIndex, absoluteBounds,
                    square ? PdfRecognizedFieldKind.CheckBox : PdfRecognizedFieldKind.Text,
                    (square ? 0.9 : 0.7) + (label is null ? 0 : 0.05),
                    suggestedName, suggestedTooltip: label));
            }
        }
        // Fields sharing a label (a row split into runs, a section repeated) need distinct names to be authored.
        var used = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < proposals.Count; i++)
        {
            string name = proposals[i].SuggestedName;
            for (int suffix = 2; !used.Add(name); suffix++)
                name = $"{proposals[i].SuggestedName}_{suffix}";
            if (name != proposals[i].SuggestedName)
                proposals[i] = proposals[i].Review(PdfFormProposalStatus.Proposed, name);
        }
        return new PdfFormRecognitionReview(proposals);
    }

    // The fewest touching, equally sized squares that read as a comb rather than separate checkboxes.
    internal const int MinimumCombCells = 3;

    private static readonly PdfFormFieldAppearanceStyle ClearAppearance = new()
    {
        BackgroundColor = null, BorderColor = null, MarkedTransparent = true
    };

    // A rectangle drawn with re, or as a closed axis-aligned outline of four corners (m l l l [l] [h]).
    private static bool IsRectangle(PdfExtractedPath path)
    {
        IReadOnlyList<PdfExtractedPathSegment> segments = path.Segments;
        if (segments.Count == 1 && segments[0].Operator == "re") return true;
        if (segments.Count is < 4 or > 6 || segments[0].Operator != "m") return false;
        int end = segments[^1].Operator == "h" ? segments.Count - 1 : segments.Count;
        var corners = new List<PdfPoint>();
        for (int i = 0; i < end; i++)
        {
            if ((i > 0 && segments[i].Operator != "l") || segments[i].Points.Count != 1) return false;
            corners.Add(segments[i].Points[0]);
        }
        if (corners.Count == 5)
        {
            if (!Near(corners[4].X, corners[0].X) || !Near(corners[4].Y, corners[0].Y)) return false;
            corners.RemoveAt(4);
        }
        else if (corners.Count != 4 || end == segments.Count) return false;
        for (int i = 0; i < 4; i++)
        {
            PdfPoint a = corners[i], b = corners[(i + 1) % 4];
            if (Near(a.X, b.X) == Near(a.Y, b.Y)) return false;
        }
        return true;
    }

    private static bool Near(double left, double right) => Math.Abs(left - right) <= 1;

    private static PdfContentBounds Offset(PdfContentBounds bounds, PdfPageInformation crop) =>
        new(bounds.Left + crop.Left, bounds.Bottom + crop.Bottom,
            bounds.Right + crop.Left, bounds.Top + crop.Bottom);

    private static PdfContentBounds Union(IReadOnlyList<PdfContentBounds> cells) =>
        new(cells.Min(cell => cell.Left), cells.Min(cell => cell.Bottom),
            cells.Max(cell => cell.Right), cells.Max(cell => cell.Top));

    // Whether the page prints text inside a box: a line whose middle height falls within it and that
    // overlaps it across more than half the narrower of the two, or by about one character (half the
    // line's height), as when a long printed line ends in a short box of its own row.
    private static bool CoversPrintedText(IReadOnlyList<PdfExtractedLine> lines, PdfContentBounds box) =>
        lines.Any(line =>
        {
            if (string.IsNullOrWhiteSpace(line.Text)) return false;
            PdfContentBounds text = line.BoundingBox;
            double middle = (text.Bottom + text.Top) / 2;
            double overlap = Math.Min(text.Right, box.Right) - Math.Max(text.Left, box.Left);
            return middle > box.Bottom && middle < box.Top
                && overlap > Math.Min(Math.Min(text.Width, box.Width) * 0.5, text.Height * 0.5);
        });

    private static bool Intersects(PdfContentBounds left, PdfContentBounds right) =>
        left.Left < right.Right && left.Right > right.Left
        && left.Bottom < right.Top && left.Top > right.Bottom;

    // Words on the field's own row name it before anything above it does, which may be a heading. A
    // checkbox takes the words after it or in front of it, any other field the words in front of it.
    private static string? FindLabel(PdfPageContent content, PdfContentBounds[] boxes,
        PdfContentBounds[] squares, PdfContentBounds field, bool square, double maximumDistance)
    {
        (string Text, double Distance)? before = Beside(content, boxes, field, after: false, maximumDistance);
        if (square)
        {
            (string Text, double Distance)? after = Beside(content, boxes, field, after: true, maximumDistance);
            if (before is not null && after is not null)
            {
                // Between two checkboxes the words could belong to either. When some follow the row's
                // last checkbox, every one of them has its words after it.
                PdfContentBounds[] row = [.. squares.Where(box => SameRow(box, field))];
                bool follow = row.Length > 1
                    ? Beside(content, boxes, row.MaxBy(box => box.Right), after: true, maximumDistance) is not null
                    : after.Value.Distance < before.Value.Distance;
                return follow ? after.Value.Text : before.Value.Text;
            }
            before ??= after;
        }
        if (before is not null) return before.Value.Text;
        return content.Lines
            .Where(line => line.BoundingBox.Bottom >= field.Top
                && line.BoundingBox.Bottom - field.Top <= maximumDistance
                && line.BoundingBox.Left < field.Right && line.BoundingBox.Right > field.Left)
            .OrderBy(line => line.BoundingBox.Bottom).ThenBy(line => line.BoundingBox.Left)
            .Select(line => LabelText(line.Text))
            .FirstOrDefault(text => text.Length > 0);
    }

    // The nearest words on the field's row, up to the next box, or all the words in it when the next
    // box is a table cell that holds them.
    private static (string Text, double Distance)? Beside(PdfPageContent content, PdfContentBounds[] boxes,
        PdfContentBounds field, bool after, double maximumDistance)
    {
        (string Text, double Distance)? nearest = null;
        foreach (PdfExtractedLine line in content.Lines)
        {
            if (!SameRow(line.BoundingBox, field) || string.IsNullOrWhiteSpace(line.Text)) continue;
            PdfExtractedWord[] words = [.. content.Words
                .Where(word => Holds(line.BoundingBox, word.BoundingBox) && !string.IsNullOrWhiteSpace(word.Text))
                .OrderBy(word => word.BoundingBox.Left)];
            double limit = after ? double.PositiveInfinity : double.NegativeInfinity;
            foreach (PdfContentBounds box in boxes)
            {
                if (!SameRow(box, field) || (after ? box.Left < field.Right - 1 : box.Right > field.Left + 1)) continue;
                bool cell = words.Any(word => Holds(box, word.BoundingBox));
                limit = after ? Math.Min(limit, cell ? box.Right : box.Left) : Math.Max(limit, cell ? box.Left : box.Right);
            }
            PdfExtractedWord[] label = [.. words.Where(word => after
                ? word.BoundingBox.Left >= field.Right - 1 && word.BoundingBox.Right <= limit + 1
                : word.BoundingBox.Right <= field.Left + 1 && word.BoundingBox.Left >= limit - 1)];
            if (label.Length == 0) continue;
            double distance = Math.Max(0, after
                ? label.Min(word => word.BoundingBox.Left) - field.Right
                : field.Left - label.Max(word => word.BoundingBox.Right));
            if (distance > maximumDistance || distance >= nearest?.Distance) continue;
            string text = LabelText(label.Length == words.Length ? line.Text : string.Join(' ',
                (PdfBidiText.HasRightToLeft(line.Text) ? label.Reverse() : label).Select(word => word.Text)));
            if (text.Length > 0) nearest = (text, distance);
        }
        return nearest;
    }

    private static string LabelText(string text) => text.Trim().TrimEnd(':', '*');

    private static bool SameRow(PdfContentBounds left, PdfContentBounds right) =>
        Math.Abs(left.Bottom + left.Top - right.Bottom - right.Top) <= Math.Max(left.Height, right.Height);

    private static bool Holds(PdfContentBounds box, PdfContentBounds text)
    {
        double x = (text.Left + text.Right) / 2, y = (text.Bottom + text.Top) / 2;
        return x >= box.Left && x <= box.Right && y >= box.Bottom && y <= box.Top;
    }

    private static string NormalizeName(string label, int pageIndex, int sequence)
    {
        string normalized = string.Join('_', label.ToLowerInvariant()
            .Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(part => new string([.. part.Where(char.IsLetterOrDigit)]))
            .Where(part => part.Length > 0));
        return normalized.Length > 0
            ? normalized : $"field_{pageIndex + 1}_{sequence}";
    }
}

/// <summary>One field proposed by a form-recognition provider.</summary>
public sealed record PdfFormFieldProposal
{
    /// <summary>Creates a validated field proposal.</summary>
    public PdfFormFieldProposal(string id, int pageIndex, PdfContentBounds bounds,
        PdfRecognizedFieldKind kind, double confidence, string suggestedName,
        PdfFormProposalStatus status = PdfFormProposalStatus.Proposed,
        string? suggestedTooltip = null, IEnumerable<string>? suggestedOptions = null,
        string? suggestedValue = null, bool suggestedReadOnly = false,
        bool suggestedRequired = false, bool suggestedChecked = false,
        bool suggestedMultiline = false, bool suggestedDoNotScroll = false,
        bool suggestedPassword = false, bool suggestedDoNotSpellCheck = false,
        bool suggestedComb = false, int? suggestedMaximumLength = null,
        PdfTextFieldAlignment suggestedAlignment = PdfTextFieldAlignment.Left,
        double suggestedFontSize = 12,
        PdfFormFieldAppearanceStyle? suggestedAppearanceStyle = null,
        bool suggestedNoExport = false,
        PdfFormFieldVisibility suggestedVisibility = PdfFormFieldVisibility.Visible,
        PdfRecognizedPushButtonAction? suggestedPushButtonAction = null,
        string? suggestedMappingName = null,
        string? suggestedDefaultValue = null,
        bool? suggestedDefaultChecked = null,
        IEnumerable<string>? suggestedOptionExportValues = null,
        bool suggestedMultiSelect = false,
        IEnumerable<string>? suggestedSelectedValues = null,
        IEnumerable<string>? suggestedDefaultValues = null,
        bool coversPrintedText = false)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("A proposal ID is required.", nameof(id));
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        if (bounds.Width <= 0 || bounds.Height <= 0) throw new ArgumentException("Field bounds must have positive dimensions.", nameof(bounds));
        if (!Enum.IsDefined(kind)) throw new ArgumentOutOfRangeException(nameof(kind));
        if (!double.IsFinite(confidence) || confidence is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(confidence));
        if (string.IsNullOrWhiteSpace(suggestedName)) throw new ArgumentException("A suggested field name is required.", nameof(suggestedName));
        if (suggestedTooltip is not null && string.IsNullOrWhiteSpace(suggestedTooltip))
            throw new ArgumentException("A suggested tooltip cannot be empty.", nameof(suggestedTooltip));
        if (suggestedMappingName is not null && string.IsNullOrWhiteSpace(suggestedMappingName))
            throw new ArgumentException(
                "A suggested export mapping name cannot be empty.", nameof(suggestedMappingName));
        string[] options = suggestedOptions?.ToArray() ?? [];
        string[] optionExportValues = suggestedOptionExportValues?.ToArray() ?? options;
        if (options.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("Suggested choices cannot be empty.", nameof(suggestedOptions));
        if (optionExportValues.Length != options.Length
            || optionExportValues.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException(
                "Suggested choice export values must match the choices and cannot be empty.",
                nameof(suggestedOptionExportValues));
        if (optionExportValues.Distinct(StringComparer.Ordinal).Count()
            != optionExportValues.Length)
            throw new ArgumentException(
                "Suggested choice export values must be unique.",
                nameof(suggestedOptionExportValues));
        if (suggestedMultiSelect && kind != PdfRecognizedFieldKind.ListBox)
            throw new ArgumentException(
                "Multiple selections can be suggested only for a list box.",
                nameof(suggestedMultiSelect));
        if (suggestedSelectedValues is not null && suggestedValue is not null)
            throw new ArgumentException(
                "Specify either one suggested value or selected values, not both.",
                nameof(suggestedSelectedValues));
        if (suggestedDefaultValues is not null && suggestedDefaultValue is not null)
            throw new ArgumentException(
                "Specify either one suggested default value or default values, not both.",
                nameof(suggestedDefaultValues));
        string[] selectedValues = suggestedSelectedValues?.ToArray()
            ?? (suggestedValue is null ? [] : [suggestedValue]);
        string[] defaultValues = suggestedDefaultValues?.ToArray()
            ?? (suggestedDefaultValue is null ? [] : [suggestedDefaultValue]);
        if ((!suggestedMultiSelect && (selectedValues.Length > 1 || defaultValues.Length > 1))
            || selectedValues.Distinct(StringComparer.Ordinal).Count() != selectedValues.Length
            || defaultValues.Distinct(StringComparer.Ordinal).Count() != defaultValues.Length)
            throw new ArgumentException(
                "Suggested selected and default values must be unique and match the field selection mode.",
                nameof(suggestedSelectedValues));
        if ((selectedValues.Length > 0 || defaultValues.Length > 0)
            && kind is not (PdfRecognizedFieldKind.Text or PdfRecognizedFieldKind.CheckBox
                or PdfRecognizedFieldKind.RadioButton or PdfRecognizedFieldKind.DropDown
                or PdfRecognizedFieldKind.EditableComboBox or PdfRecognizedFieldKind.ListBox
                or PdfRecognizedFieldKind.PushButton))
            throw new ArgumentException(
                "The proposed field type does not accept a value.",
                nameof(suggestedSelectedValues));
        if (kind is PdfRecognizedFieldKind.DropDown or PdfRecognizedFieldKind.ListBox
            && selectedValues.Concat(defaultValues).Any(value =>
                !optionExportValues.Contains(value, StringComparer.Ordinal)))
            throw new ArgumentException(
                "Every suggested selection must match a choice export value.",
                nameof(suggestedSelectedValues));
        if (suggestedValue is not null && string.IsNullOrWhiteSpace(suggestedValue))
            throw new ArgumentException("A suggested value cannot be empty.", nameof(suggestedValue));
        if (suggestedValue is not null
            && kind is PdfRecognizedFieldKind.DropDown or PdfRecognizedFieldKind.ListBox
            && !optionExportValues.Contains(suggestedValue, StringComparer.Ordinal))
            throw new ArgumentException("The suggested value must match a suggested choice.", nameof(suggestedValue));
        if (suggestedDefaultValue is not null && string.IsNullOrWhiteSpace(suggestedDefaultValue))
            throw new ArgumentException(
                "A suggested default value cannot be empty.", nameof(suggestedDefaultValue));
        if (suggestedDefaultValue is not null
            && kind is not (PdfRecognizedFieldKind.Text or PdfRecognizedFieldKind.DropDown
                or PdfRecognizedFieldKind.EditableComboBox or PdfRecognizedFieldKind.ListBox))
            throw new ArgumentException(
                "A default value can be suggested only for a text or choice field.",
                nameof(suggestedDefaultValue));
        if (suggestedDefaultValue is not null
            && kind is PdfRecognizedFieldKind.DropDown or PdfRecognizedFieldKind.ListBox
            && !optionExportValues.Contains(suggestedDefaultValue, StringComparer.Ordinal))
            throw new ArgumentException(
                "The suggested default value must match a suggested choice.",
                nameof(suggestedDefaultValue));
        if (suggestedChecked && kind is not (PdfRecognizedFieldKind.CheckBox
                or PdfRecognizedFieldKind.RadioButton))
            throw new ArgumentException(
                "A selected state can be suggested only for a checkbox or radio option.",
                nameof(suggestedChecked));
        if (suggestedDefaultChecked.HasValue
            && kind is not (PdfRecognizedFieldKind.CheckBox
                or PdfRecognizedFieldKind.RadioButton))
            throw new ArgumentException(
                "A default selected state can be suggested only for a checkbox or radio option.",
                nameof(suggestedDefaultChecked));
        if (suggestedMultiline && kind != PdfRecognizedFieldKind.Text)
            throw new ArgumentException(
                "Multiline behavior can be suggested only for a text field.",
                nameof(suggestedMultiline));
        if (suggestedDoNotScroll && kind != PdfRecognizedFieldKind.Text)
            throw new ArgumentException(
                "No-scroll behavior can be suggested only for a text field.",
                nameof(suggestedDoNotScroll));
        if ((suggestedPassword || suggestedDoNotSpellCheck || suggestedComb
                || suggestedMaximumLength.HasValue)
            && kind != PdfRecognizedFieldKind.Text)
            throw new ArgumentException(
                "Text-entry behavior can be suggested only for a text field.", nameof(kind));
        if (suggestedMaximumLength <= 0)
            throw new ArgumentOutOfRangeException(nameof(suggestedMaximumLength));
        if (suggestedPassword && suggestedMultiline)
            throw new ArgumentException("A password field cannot be multiline.", nameof(suggestedPassword));
        if (suggestedComb && (!suggestedMaximumLength.HasValue
                || suggestedMultiline || suggestedPassword))
            throw new ArgumentException(
                "A comb field requires a maximum length and cannot be multiline or password protected.",
                nameof(suggestedComb));
        if (!Enum.IsDefined(suggestedAlignment))
            throw new ArgumentOutOfRangeException(nameof(suggestedAlignment));
        if (!double.IsFinite(suggestedFontSize) || suggestedFontSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(suggestedFontSize));
        suggestedAppearanceStyle = ValidateAppearance(suggestedAppearanceStyle);
        if (!Enum.IsDefined(suggestedVisibility))
            throw new ArgumentOutOfRangeException(nameof(suggestedVisibility));
        if (suggestedPushButtonAction is not null
            && kind != PdfRecognizedFieldKind.PushButton)
            throw new ArgumentException(
                "A push-button action can be suggested only for a push button.",
                nameof(suggestedPushButtonAction));
        if (suggestedAlignment != PdfTextFieldAlignment.Left
            && kind is not (PdfRecognizedFieldKind.Text or PdfRecognizedFieldKind.DropDown
                or PdfRecognizedFieldKind.EditableComboBox or PdfRecognizedFieldKind.ListBox
                or PdfRecognizedFieldKind.PushButton))
            throw new ArgumentException(
                "Alignment can be suggested only for a text, choice, or push-button field.",
                nameof(suggestedAlignment));
        if (!Enum.IsDefined(status)) throw new ArgumentOutOfRangeException(nameof(status));
        Id = id;
        PageIndex = pageIndex;
        Bounds = bounds;
        Kind = kind;
        Confidence = confidence;
        SuggestedName = suggestedName;
        SuggestedTooltip = suggestedTooltip;
        SuggestedOptions = Array.AsReadOnly(options);
        SuggestedOptionExportValues = Array.AsReadOnly(optionExportValues);
        SuggestedValue = selectedValues.FirstOrDefault();
        SuggestedValues = Array.AsReadOnly(selectedValues);
        SuggestedReadOnly = suggestedReadOnly;
        SuggestedRequired = suggestedRequired;
        SuggestedChecked = suggestedChecked;
        SuggestedMultiline = suggestedMultiline;
        SuggestedDoNotScroll = suggestedDoNotScroll;
        SuggestedPassword = suggestedPassword;
        SuggestedDoNotSpellCheck = suggestedDoNotSpellCheck;
        SuggestedComb = suggestedComb;
        SuggestedMaximumLength = suggestedMaximumLength;
        SuggestedAlignment = suggestedAlignment;
        SuggestedFontSize = suggestedFontSize;
        SuggestedAppearanceStyle = suggestedAppearanceStyle;
        SuggestedNoExport = suggestedNoExport;
        SuggestedVisibility = suggestedVisibility;
        SuggestedPushButtonAction = suggestedPushButtonAction;
        SuggestedMappingName = suggestedMappingName;
        SuggestedDefaultValue = defaultValues.FirstOrDefault();
        SuggestedDefaultValues = Array.AsReadOnly(defaultValues);
        SuggestedDefaultChecked = suggestedDefaultChecked;
        SuggestedMultiSelect = suggestedMultiSelect;
        CoversPrintedText = coversPrintedText;
        Status = status;
    }

    /// <summary>Gets the stable proposal ID.</summary>
    public string Id { get; }
    /// <summary>Gets the zero-based page index.</summary>
    public int PageIndex { get; }
    /// <summary>Gets the proposed field bounds in unrotated, absolute PDF page coordinates.</summary>
    public PdfContentBounds Bounds { get; }
    /// <summary>Gets the proposed field type.</summary>
    public PdfRecognizedFieldKind Kind { get; }
    /// <summary>Gets recognition confidence from zero through one.</summary>
    public double Confidence { get; }
    /// <summary>Gets the proposed field name.</summary>
    public string SuggestedName { get; }
    /// <summary>Gets the proposed user-facing field description.</summary>
    public string? SuggestedTooltip { get; }
    /// <summary>Gets the proposed choices for a choice field.</summary>
    public IReadOnlyList<string> SuggestedOptions { get; }
    /// <summary>Gets the proposed exported value for each displayed choice.</summary>
    public IReadOnlyList<string> SuggestedOptionExportValues { get; }
    /// <summary>Gets the proposed text, selected choice, or button export value.</summary>
    public string? SuggestedValue { get; }
    /// <summary>Gets every proposed selected export value.</summary>
    public IReadOnlyList<string> SuggestedValues { get; }
    /// <summary>Gets whether the proposed field should be read-only.</summary>
    public bool SuggestedReadOnly { get; }
    /// <summary>Gets whether the proposed field should require a value.</summary>
    public bool SuggestedRequired { get; }
    /// <summary>Gets whether a proposed checkbox or radio option should initially be selected.</summary>
    public bool SuggestedChecked { get; }
    /// <summary>Gets whether a proposed text field should accept multiple lines.</summary>
    public bool SuggestedMultiline { get; }
    /// <summary>Gets whether a proposed text field should disable viewer scrolling.</summary>
    public bool SuggestedDoNotScroll { get; }
    /// <summary>Gets whether the proposed text value is visually obscured.</summary>
    public bool SuggestedPassword { get; }
    /// <summary>Gets whether viewer spell checking is disabled for the proposed text field.</summary>
    public bool SuggestedDoNotSpellCheck { get; }
    /// <summary>Gets whether the proposed text field uses equally spaced character cells.</summary>
    public bool SuggestedComb { get; }
    /// <summary>Gets the proposed maximum text length.</summary>
    public int? SuggestedMaximumLength { get; }
    /// <summary>Gets the proposed horizontal text or choice alignment.</summary>
    public PdfTextFieldAlignment SuggestedAlignment { get; }
    /// <summary>Gets the proposed appearance font size in points.</summary>
    public double SuggestedFontSize { get; }
    /// <summary>Gets the proposed widget colors and border geometry.</summary>
    public PdfFormFieldAppearanceStyle SuggestedAppearanceStyle { get; }
    /// <summary>Gets whether the proposed field is omitted from form submission.</summary>
    public bool SuggestedNoExport { get; }
    /// <summary>Gets the proposed screen and print visibility.</summary>
    public PdfFormFieldVisibility SuggestedVisibility { get; }
    /// <summary>Gets the reviewed safe action for a proposed push button.</summary>
    public PdfRecognizedPushButtonAction? SuggestedPushButtonAction { get; }
    /// <summary>Gets the proposed export mapping name.</summary>
    public string? SuggestedMappingName { get; }
    /// <summary>Gets the value restored when the proposed field is reset.</summary>
    public string? SuggestedDefaultValue { get; }
    /// <summary>Gets every export value restored when the proposed field is reset.</summary>
    public IReadOnlyList<string> SuggestedDefaultValues { get; }
    /// <summary>Gets whether reset selects the proposed checkbox or radio option.</summary>
    public bool? SuggestedDefaultChecked { get; }
    /// <summary>Gets whether the proposed list box accepts multiple selections.</summary>
    public bool SuggestedMultiSelect { get; }
    /// <summary>Gets the current review state.</summary>
    public PdfFormProposalStatus Status { get; }
    /// <summary>Gets whether the page already prints text inside the proposed field, so it is likely
    /// filled in already and a reviewer may want to leave it out.</summary>
    public bool CoversPrintedText { get; }

    internal PdfFormFieldProposal Review(PdfFormProposalStatus status, string? name = null,
        PdfRecognizedFieldKind? kind = null, PdfContentBounds? bounds = null,
        string? tooltip = null, IEnumerable<string>? options = null, string? value = null,
        bool? readOnly = null, bool? required = null, bool? isChecked = null,
        bool? multiline = null, bool? doNotScroll = null,
        bool? password = null, bool? doNotSpellCheck = null,
        bool? comb = null, int? maximumLength = null,
        PdfTextFieldAlignment? alignment = null, double? fontSize = null,
        PdfFormFieldAppearanceStyle? appearanceStyle = null, bool? noExport = null,
        PdfFormFieldVisibility? visibility = null,
        PdfRecognizedPushButtonAction? pushButtonAction = null,
        string? mappingName = null, string? defaultValue = null,
        bool? defaultChecked = null,
        IEnumerable<string>? optionExportValues = null,
        bool? multiSelect = null, IEnumerable<string>? selectedValues = null,
        IEnumerable<string>? defaultValues = null) =>
        new(Id, PageIndex, bounds ?? Bounds, kind ?? Kind, Confidence, name ?? SuggestedName,
            status, tooltip ?? SuggestedTooltip, options ?? SuggestedOptions,
            null,
            readOnly ?? SuggestedReadOnly, required ?? SuggestedRequired,
            isChecked ?? SuggestedChecked, multiline ?? SuggestedMultiline,
            doNotScroll ?? SuggestedDoNotScroll, password ?? SuggestedPassword,
            doNotSpellCheck ?? SuggestedDoNotSpellCheck, comb ?? SuggestedComb,
            maximumLength ?? SuggestedMaximumLength, alignment ?? SuggestedAlignment,
            fontSize ?? SuggestedFontSize, appearanceStyle ?? SuggestedAppearanceStyle,
            noExport ?? SuggestedNoExport, visibility ?? SuggestedVisibility,
            pushButtonAction ?? SuggestedPushButtonAction,
            mappingName ?? SuggestedMappingName,
            null,
            defaultChecked ?? SuggestedDefaultChecked,
            optionExportValues ?? (options is null
                ? SuggestedOptionExportValues : options),
            multiSelect ?? SuggestedMultiSelect,
            selectedValues ?? (value is null ? SuggestedValues : [value]),
            defaultValues ?? (defaultValue is null ? SuggestedDefaultValues : [defaultValue]),
            CoversPrintedText);

    internal PdfFormFieldProposal Duplicate(string id, int pageIndex,
        PdfContentBounds bounds, string suggestedName) =>
        new(id, pageIndex, bounds, Kind, Confidence, suggestedName,
            PdfFormProposalStatus.Proposed, SuggestedTooltip, SuggestedOptions, null,
            SuggestedReadOnly, SuggestedRequired, SuggestedChecked, SuggestedMultiline,
            SuggestedDoNotScroll, SuggestedPassword, SuggestedDoNotSpellCheck,
            SuggestedComb, SuggestedMaximumLength, SuggestedAlignment, SuggestedFontSize,
            SuggestedAppearanceStyle, SuggestedNoExport, SuggestedVisibility,
            SuggestedPushButtonAction, SuggestedMappingName, null,
            SuggestedDefaultChecked, SuggestedOptionExportValues, SuggestedMultiSelect,
            SuggestedValues, SuggestedDefaultValues, CoversPrintedText);

    private static PdfFormFieldAppearanceStyle ValidateAppearance(
        PdfFormFieldAppearanceStyle? style)
    {
        style ??= new PdfFormFieldAppearanceStyle();
        if (!double.IsFinite(style.BorderWidth) || style.BorderWidth < 0
            || !Enum.IsDefined(style.BorderStyle))
            throw new ArgumentOutOfRangeException(nameof(style));
        double[]? dash = style.DashPattern?.ToArray();
        if (style.BorderStyle == PdfFormFieldBorderStyle.Dashed)
        {
            dash ??= [3];
            if (dash.Length == 0 || dash.Any(value => !double.IsFinite(value) || value < 0)
                || dash.All(value => value == 0))
                throw new ArgumentException("A dashed field border requires a valid dash pattern.", nameof(style));
        }
        else if (dash is not null)
            throw new ArgumentException("A dash pattern requires a dashed field border.", nameof(style));
        return style with { DashPattern = dash };
    }
}

/// <summary>An immutable review boundary between field detection and AcroForm authoring.</summary>
public sealed partial class PdfFormRecognitionReview
{
    private static readonly PdfFormRecognitionCompactJsonContext CompactJson = new(
        new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
    private readonly PdfFormFieldProposal[] _proposals;

    /// <summary>Creates a review from untrusted recognition proposals.</summary>
    public PdfFormRecognitionReview(IEnumerable<PdfFormFieldProposal> proposals)
    {
        ArgumentNullException.ThrowIfNull(proposals);
        _proposals = [.. proposals.OrderBy(item => item.PageIndex).ThenByDescending(item => item.Bounds.Top).ThenBy(item => item.Bounds.Left)];
        if (_proposals.Select(item => item.Id).Distinct(StringComparer.Ordinal).Count() != _proposals.Length)
            throw new ArgumentException("Form proposal IDs must be unique.", nameof(proposals));
        Proposals = Array.AsReadOnly(_proposals);
    }

    /// <summary>Gets proposals in visual page order.</summary>
    public IReadOnlyList<PdfFormFieldProposal> Proposals { get; }
    /// <summary>Gets whether every proposal has an explicit decision.</summary>
    public bool IsReadyToApply => _proposals.Length > 0
        && _proposals.All(item => item.Status != PdfFormProposalStatus.Proposed);
    /// <summary>Gets only proposals accepted for later authoring.</summary>
    public IReadOnlyList<PdfFormFieldProposal> Accepted => Array.AsReadOnly(_proposals
        .Where(item => item.Status == PdfFormProposalStatus.Accepted).ToArray());

    /// <summary>Exports ordered proposals and review decisions as stable JSON.</summary>
    public string ToJson(bool indented = false)
    {
        var report = new PdfFormRecognitionJson(1, IsReadyToApply, CanAddFields, _proposals);
        JsonNode node = JsonSerializer.SerializeToNode(report, CompactJson.PdfFormRecognitionJson)!;
        foreach ((JsonNode? item, PdfFormFieldProposal proposal) in node["proposals"]!.AsArray().Zip(_proposals))
        {
            JsonObject entry = item!.AsObject();
            AddName(entry, "kind", proposal.Kind);
            AddName(entry, "status", proposal.Status);
            AddName(entry, "suggestedAlignment", proposal.SuggestedAlignment);
            AddName(entry, "suggestedVisibility", proposal.SuggestedVisibility);
            if (entry["suggestedAppearanceStyle"] is JsonObject style && proposal.SuggestedAppearanceStyle is not null)
                AddName(style, "borderStyle", proposal.SuggestedAppearanceStyle.BorderStyle);
        }
        using var output = new MemoryStream();
        using (var writer = new Utf8JsonWriter(output, new JsonWriterOptions { Indented = indented })) node.WriteTo(writer);
        return Encoding.UTF8.GetString(output.GetBuffer(), 0, (int)output.Length);

        // The number stays for programs that read it. The word stands beside it for people.
        static void AddName<T>(JsonObject entry, string property, T value) where T : struct, Enum =>
            entry.Insert(entry.IndexOf(property) + 1, property + "Name", JsonNamingPolicy.CamelCase.ConvertName(value.ToString()));
    }

    // "Ready" means somebody decided on every proposal, which a new report never is. This says whether
    // the fields could be added once they are accepted.
    private bool CanAddFields => _proposals.Any(item => item.Status != PdfFormProposalStatus.Rejected)
        && _proposals.All(item => item.Status == PdfFormProposalStatus.Rejected || CanAuthor(item));

    /// <summary>Formats ordered form proposals and their review decisions.</summary>
    public string ToText()
    {
        var output = new StringBuilder();
        output.Append("Form proposals: ").Append(_proposals.Length.ToString(CultureInfo.InvariantCulture))
            .Append(", accepted ").Append(Accepted.Count.ToString(CultureInfo.InvariantCulture))
            .Append(", pending ").Append(_proposals.Count(item => item.Status == PdfFormProposalStatus.Proposed)
                .ToString(CultureInfo.InvariantCulture))
            .Append(", rejected ").AppendLine(_proposals.Count(item => item.Status == PdfFormProposalStatus.Rejected)
                .ToString(CultureInfo.InvariantCulture));
        output.Append("Ready to apply: ").AppendLine(IsReadyToApply ? "yes" : "no");
        output.Append("Can be added: ").AppendLine(CanAddFields ? "yes" : "no");
        foreach (PdfFormFieldProposal proposal in _proposals)
        {
            output.Append("  ").Append(proposal.Id).Append(": page ")
                .Append((proposal.PageIndex + 1).ToString(CultureInfo.InvariantCulture))
                .Append(", ").Append(proposal.Kind).Append(", ").Append(proposal.Status)
                .Append(", name \"").Append(OneLine(proposal.SuggestedName)).Append("\", confidence ")
                .AppendLine(proposal.Confidence.ToString("0.###", CultureInfo.InvariantCulture));
            output.Append("    Bounds: ").Append(proposal.Bounds.Left.ToString("R", CultureInfo.InvariantCulture))
                .Append(", ").Append(proposal.Bounds.Bottom.ToString("R", CultureInfo.InvariantCulture))
                .Append(" to ").Append(proposal.Bounds.Right.ToString("R", CultureInfo.InvariantCulture))
                .Append(", ").AppendLine(proposal.Bounds.Top.ToString("R", CultureInfo.InvariantCulture));
            if (!string.IsNullOrWhiteSpace(proposal.SuggestedTooltip))
                output.Append("    Tooltip: \"").Append(OneLine(proposal.SuggestedTooltip)).AppendLine("\"");
        }
        return output.ToString().TrimEnd();
    }

    private static string OneLine(string value) =>
        value.Replace("\r", " ", StringComparison.Ordinal)
            .Replace("\n", " ", StringComparison.Ordinal);

    /// <summary>Returns a new review with a proposal accepted and optionally adjusted.</summary>
    public PdfFormRecognitionReview Accept(string id, string? name = null,
        PdfRecognizedFieldKind? kind = null, PdfContentBounds? bounds = null,
        string? tooltip = null, IEnumerable<string>? options = null, string? value = null,
        bool? readOnly = null, bool? required = null, bool? isChecked = null,
        bool? multiline = null, bool? doNotScroll = null,
        bool? password = null, bool? doNotSpellCheck = null,
        bool? comb = null, int? maximumLength = null,
        PdfTextFieldAlignment? alignment = null, double? fontSize = null,
        PdfFormFieldAppearanceStyle? appearanceStyle = null, bool? noExport = null,
        PdfFormFieldVisibility? visibility = null,
        PdfRecognizedPushButtonAction? pushButtonAction = null,
        string? mappingName = null, string? defaultValue = null,
        bool? defaultChecked = null,
        IEnumerable<string>? optionExportValues = null,
        bool? multiSelect = null, IEnumerable<string>? selectedValues = null,
        IEnumerable<string>? defaultValues = null) =>
        Change(id, item => item.Review(
            PdfFormProposalStatus.Accepted, name, kind, bounds, tooltip, options, value,
            readOnly, required, isChecked, multiline, doNotScroll,
            password, doNotSpellCheck, comb, maximumLength, alignment,
            fontSize, appearanceStyle, noExport, visibility, pushButtonAction,
            mappingName, defaultValue, defaultChecked, optionExportValues,
            multiSelect, selectedValues, defaultValues));

    /// <summary>Returns a new review with a proposal rejected.</summary>
    public PdfFormRecognitionReview Reject(string id) =>
        Change(id, item => item.Review(PdfFormProposalStatus.Rejected));

    /// <summary>Returns a new review with all selected proposals accepted.</summary>
    public PdfFormRecognitionReview AcceptMany(IEnumerable<string> ids) =>
        ChangeMany(ids, item => item.Review(PdfFormProposalStatus.Accepted));

    /// <summary>Returns a new review with all selected proposals rejected.</summary>
    public PdfFormRecognitionReview RejectMany(IEnumerable<string> ids) =>
        ChangeMany(ids, item => item.Review(PdfFormProposalStatus.Rejected));

    /// <summary>Returns a new review with selected proposals aligned on one page.</summary>
    public PdfFormRecognitionReview Align(
        IEnumerable<string> ids, PdfFormProposalAlignment alignment)
    {
        if (!Enum.IsDefined(alignment))
            throw new ArgumentOutOfRangeException(nameof(alignment));
        PdfFormFieldProposal[] selected = SelectForLayout(ids, 2);
        double left = selected.Min(item => item.Bounds.Left);
        double right = selected.Max(item => item.Bounds.Right);
        double bottom = selected.Min(item => item.Bounds.Bottom);
        double top = selected.Max(item => item.Bounds.Top);
        double horizontalCenter = (left + right) / 2;
        double verticalCenter = (bottom + top) / 2;
        var replacements = selected.ToDictionary(item => item.Id, item =>
        {
            PdfContentBounds bounds = item.Bounds;
            double newLeft = alignment switch
            {
                PdfFormProposalAlignment.Left => left,
                PdfFormProposalAlignment.HorizontalCenter =>
                    horizontalCenter - bounds.Width / 2,
                PdfFormProposalAlignment.Right => right - bounds.Width,
                _ => bounds.Left
            };
            double newBottom = alignment switch
            {
                PdfFormProposalAlignment.Bottom => bottom,
                PdfFormProposalAlignment.VerticalCenter =>
                    verticalCenter - bounds.Height / 2,
                PdfFormProposalAlignment.Top => top - bounds.Height,
                _ => bounds.Bottom
            };
            return new PdfContentBounds(newLeft, newBottom,
                newLeft + bounds.Width, newBottom + bounds.Height);
        }, StringComparer.Ordinal);
        return ReplaceBounds(replacements);
    }

    /// <summary>Returns a new review with equal gaps between selected proposals on one page.</summary>
    public PdfFormRecognitionReview Distribute(
        IEnumerable<string> ids, PdfFormProposalDistribution distribution)
    {
        if (!Enum.IsDefined(distribution))
            throw new ArgumentOutOfRangeException(nameof(distribution));
        PdfFormFieldProposal[] selected = SelectForLayout(ids, 3);
        PdfFormFieldProposal[] ordered = distribution == PdfFormProposalDistribution.Horizontal
            ? [.. selected.OrderBy(item => item.Bounds.Left).ThenBy(item => item.Id)]
            : [.. selected.OrderBy(item => item.Bounds.Bottom).ThenBy(item => item.Id)];
        double start = distribution == PdfFormProposalDistribution.Horizontal
            ? ordered[0].Bounds.Left : ordered[0].Bounds.Bottom;
        double end = distribution == PdfFormProposalDistribution.Horizontal
            ? ordered[^1].Bounds.Right : ordered[^1].Bounds.Top;
        double occupied = ordered.Sum(item =>
            distribution == PdfFormProposalDistribution.Horizontal
                ? item.Bounds.Width : item.Bounds.Height);
        double gap = (end - start - occupied) / (ordered.Length - 1);
        if (gap < 0)
            throw new InvalidOperationException(
                "The selected form proposals overlap the available distribution span.");
        var replacements = new Dictionary<string, PdfContentBounds>(StringComparer.Ordinal);
        double cursor = start;
        foreach (PdfFormFieldProposal item in ordered)
        {
            PdfContentBounds bounds = item.Bounds;
            double newLeft = distribution == PdfFormProposalDistribution.Horizontal
                ? cursor : bounds.Left;
            double newBottom = distribution == PdfFormProposalDistribution.Vertical
                ? cursor : bounds.Bottom;
            replacements[item.Id] = new PdfContentBounds(newLeft, newBottom,
                newLeft + bounds.Width, newBottom + bounds.Height);
            cursor += (distribution == PdfFormProposalDistribution.Horizontal
                ? bounds.Width : bounds.Height) + gap;
        }
        return ReplaceBounds(replacements);
    }

    /// <summary>Returns a new review with an editable copy awaiting its own decision.</summary>
    public PdfFormRecognitionReview Duplicate(string sourceId, string newId,
        string suggestedName, PdfContentBounds bounds, int? pageIndex = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(newId);
        if (_proposals.Any(item => string.Equals(item.Id, newId, StringComparison.Ordinal)))
            throw new ArgumentException($"Form proposal ID '{newId}' is already in use.", nameof(newId));
        PdfFormFieldProposal source = Find(sourceId);
        PdfFormFieldProposal duplicate = source.Duplicate(
            newId, pageIndex ?? source.PageIndex, bounds, suggestedName);
        return new PdfFormRecognitionReview(_proposals.Append(duplicate));
    }

    /// <summary>Creates accepted basic and choice fields in an existing document.</summary>
    public byte[] ApplyAccepted(PdfDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!IsReadyToApply)
            throw new InvalidOperationException(
                "Every form proposal must be accepted or rejected before authoring.");
        PdfFormFieldProposal? unsupported = Accepted.FirstOrDefault(item => !CanAuthor(item));
        if (unsupported is not null)
            throw new NotSupportedException(
                $"Accepted {unsupported.Kind} proposal '{unsupported.Id}' requires additional authoring choices.");
        if (Accepted.Count == 0) return CopySource(document);
        PdfFormFieldProposal[][] radioGroups = [.. Accepted
            .Where(item => item.Kind == PdfRecognizedFieldKind.RadioButton)
            .GroupBy(item => item.SuggestedName, StringComparer.Ordinal)
            .Select(group => group.ToArray())];
        PdfFormFieldProposal[]? invalidRadioGroup = radioGroups.FirstOrDefault(group =>
            group.Length < 2 || group.Select(item => item.SuggestedValue)
                .Distinct(StringComparer.Ordinal).Count() != group.Length
            || group.Count(item => item.SuggestedChecked) > 1
            || group.Count(item => item.SuggestedDefaultChecked == true) > 1);
        if (invalidRadioGroup is not null)
            throw new NotSupportedException(
                $"Radio group '{invalidRadioGroup[0].SuggestedName}' requires at least two unique options and no more than one selection.");
        var editor = new PdfIncrementalPageEditor(document);
        foreach (PdfFormFieldProposal proposal in Accepted)
        {
            PdfContentBounds bounds = proposal.Bounds;
            PdfFormFieldMetadata? metadata = proposal.SuggestedTooltip is null
                    && proposal.SuggestedMappingName is null ? null
                : new PdfFormFieldMetadata
                {
                    Tooltip = proposal.SuggestedTooltip,
                    MappingName = proposal.SuggestedMappingName
                };
            var fieldOptions = new PdfFormFieldOptions
            {
                ReadOnly = proposal.SuggestedReadOnly,
                Required = proposal.SuggestedRequired,
                NoExport = proposal.SuggestedNoExport,
                Visibility = proposal.SuggestedVisibility
            };
            switch (proposal.Kind)
            {
                case PdfRecognizedFieldKind.Text:
                    editor.AddTextField(proposal.PageIndex, proposal.SuggestedName,
                        bounds.Left, bounds.Bottom, bounds.Width, bounds.Height,
                        value: proposal.SuggestedValue ?? string.Empty,
                        options: new PdfTextFieldOptions
                        {
                            ReadOnly = proposal.SuggestedReadOnly,
                            Required = proposal.SuggestedRequired,
                            NoExport = proposal.SuggestedNoExport,
                            Visibility = proposal.SuggestedVisibility,
                            Multiline = proposal.SuggestedMultiline,
                            Password = proposal.SuggestedPassword,
                            DoNotSpellCheck = proposal.SuggestedDoNotSpellCheck,
                            DoNotScroll = proposal.SuggestedDoNotScroll,
                            Comb = proposal.SuggestedComb,
                            MaximumLength = proposal.SuggestedMaximumLength,
                            Alignment = proposal.SuggestedAlignment
                        },
                        fontSize: proposal.SuggestedFontSize,
                        fieldMetadata: metadata,
                        defaultValue: proposal.SuggestedDefaultValue,
                        appearanceStyle: proposal.SuggestedAppearanceStyle);
                    break;
                case PdfRecognizedFieldKind.CheckBox:
                    editor.AddCheckBox(proposal.PageIndex, proposal.SuggestedName,
                        bounds.Left, bounds.Bottom, bounds.Width, bounds.Height,
                        isChecked: proposal.SuggestedChecked,
                        exportValue: proposal.SuggestedValue ?? "Yes",
                        fieldMetadata: metadata, options: fieldOptions,
                        defaultChecked: proposal.SuggestedDefaultChecked,
                        appearanceStyle: proposal.SuggestedAppearanceStyle);
                    break;
                case PdfRecognizedFieldKind.DropDown:
                case PdfRecognizedFieldKind.EditableComboBox:
                    editor.AddComboBoxOptions(proposal.PageIndex, proposal.SuggestedName,
                        bounds.Left, bounds.Bottom, bounds.Width, bounds.Height,
                        ChoiceOptions(proposal), proposal.SuggestedValue,
                        editable: proposal.Kind == PdfRecognizedFieldKind.EditableComboBox,
                        fontSize: proposal.SuggestedFontSize,
                        fieldMetadata: metadata, fieldOptions: fieldOptions,
                        choiceOptions: new PdfChoiceFieldOptions
                        {
                            Alignment = proposal.SuggestedAlignment,
                            DefaultSelectedExportValues = proposal.SuggestedDefaultValue is null
                                ? null : [proposal.SuggestedDefaultValue],
                            AppearanceStyle = proposal.SuggestedAppearanceStyle
                        });
                    break;
                case PdfRecognizedFieldKind.ListBox:
                    var choiceOptions = new PdfChoiceFieldOptions
                    {
                        Alignment = proposal.SuggestedAlignment,
                        DefaultSelectedExportValues = proposal.SuggestedDefaultValues.Count == 0
                            ? null : proposal.SuggestedDefaultValues,
                        AppearanceStyle = proposal.SuggestedAppearanceStyle
                    };
                    if (proposal.SuggestedMultiSelect)
                        editor.AddMultiSelectListBoxOptions(proposal.PageIndex,
                            proposal.SuggestedName, bounds.Left, bounds.Bottom,
                            bounds.Width, bounds.Height, ChoiceOptions(proposal),
                            proposal.SuggestedValues, fontSize: proposal.SuggestedFontSize,
                            fieldMetadata: metadata, fieldOptions: fieldOptions,
                            choiceOptions: choiceOptions);
                    else
                        editor.AddListBoxOptions(proposal.PageIndex, proposal.SuggestedName,
                            bounds.Left, bounds.Bottom, bounds.Width, bounds.Height,
                            ChoiceOptions(proposal), proposal.SuggestedValue,
                            fontSize: proposal.SuggestedFontSize,
                            fieldMetadata: metadata, fieldOptions: fieldOptions,
                            choiceOptions: choiceOptions);
                    break;
                case PdfRecognizedFieldKind.PushButton:
                    AddPushButton(editor, proposal, bounds, metadata, fieldOptions);
                    break;
                case PdfRecognizedFieldKind.Signature:
                    editor.AddSignatureField(proposal.PageIndex, proposal.SuggestedName,
                        bounds.Left, bounds.Bottom, bounds.Width, bounds.Height,
                        fieldMetadata: metadata, fieldOptions: fieldOptions,
                        fontSize: proposal.SuggestedFontSize,
                        appearanceStyle: proposal.SuggestedAppearanceStyle);
                    break;
            }
        }
        foreach (PdfFormFieldProposal[] group in radioGroups)
        {
            if (group.Any(proposal => proposal.SuggestedReadOnly != group[0].SuggestedReadOnly
                || proposal.SuggestedRequired != group[0].SuggestedRequired
                || proposal.SuggestedNoExport != group[0].SuggestedNoExport
                || proposal.SuggestedVisibility != group[0].SuggestedVisibility
                || proposal.SuggestedMappingName != group[0].SuggestedMappingName
                || proposal.SuggestedAppearanceStyle != group[0].SuggestedAppearanceStyle))
                throw new NotSupportedException(
                    $"Radio group '{group[0].SuggestedName}' has inconsistent field requirements.");
            PdfFormFieldMetadata? metadata = group[0].SuggestedTooltip is null
                    && group[0].SuggestedMappingName is null ? null
                : new PdfFormFieldMetadata
                {
                    Tooltip = group[0].SuggestedTooltip,
                    MappingName = group[0].SuggestedMappingName
                };
            editor.AddRadioGroup(group[0].SuggestedName, group.Select(proposal =>
                new PdfRadioButtonOption(proposal.PageIndex, proposal.Bounds.Left,
                    proposal.Bounds.Bottom, proposal.Bounds.Width, proposal.Bounds.Height,
                    proposal.SuggestedValue!)),
                selectedValue: group.SingleOrDefault(proposal => proposal.SuggestedChecked)
                    ?.SuggestedValue,
                defaultSelectedValue: group.SingleOrDefault(
                    proposal => proposal.SuggestedDefaultChecked == true)?.SuggestedValue,
                fieldMetadata: metadata,
                fieldOptions: new PdfFormFieldOptions
                {
                    ReadOnly = group[0].SuggestedReadOnly,
                    Required = group[0].SuggestedRequired,
                    NoExport = group[0].SuggestedNoExport,
                    Visibility = group[0].SuggestedVisibility
                },
                radioOptions: new PdfRadioGroupOptions
                {
                    AppearanceStyle = group[0].SuggestedAppearanceStyle
        });
    }

        return editor.Build();
    }

    private static byte[] CopySource(PdfDocument document) => document.Source.ToArray();

    private static PdfChoiceOption[] ChoiceOptions(PdfFormFieldProposal proposal) =>
        [.. proposal.SuggestedOptions.Select((displayValue, index) =>
            new PdfChoiceOption(
                proposal.SuggestedOptionExportValues[index], displayValue))];

    private static void AddPushButton(PdfIncrementalPageEditor editor,
        PdfFormFieldProposal proposal, PdfContentBounds bounds,
        PdfFormFieldMetadata? metadata, PdfFormFieldOptions fieldOptions)
    {
        PdfRecognizedPushButtonAction action = proposal.SuggestedPushButtonAction!;
        var appearance = new PdfPushButtonAppearanceOptions
        {
            Alignment = proposal.SuggestedAlignment
        };
        switch (action.Kind)
        {
            case PdfRecognizedPushButtonActionKind.Uri:
                editor.AddUriPushButton(proposal.PageIndex, proposal.SuggestedName,
                    bounds.Left, bounds.Bottom, bounds.Width, bounds.Height,
                    proposal.SuggestedValue!, action.Target!, proposal.SuggestedFontSize,
                    fieldMetadata: metadata, fieldOptions: fieldOptions,
                    appearanceStyle: proposal.SuggestedAppearanceStyle,
                    appearanceOptions: appearance);
                break;
            case PdfRecognizedPushButtonActionKind.Page:
                editor.AddPagePushButton(proposal.PageIndex, proposal.SuggestedName,
                    bounds.Left, bounds.Bottom, bounds.Width, bounds.Height,
                    proposal.SuggestedValue!, action.PageIndex!.Value,
                    fontSize: proposal.SuggestedFontSize,
                    fieldMetadata: metadata, fieldOptions: fieldOptions,
                    appearanceStyle: proposal.SuggestedAppearanceStyle,
                    appearanceOptions: appearance);
                break;
            case PdfRecognizedPushButtonActionKind.NamedDestination:
                editor.AddNamedDestinationPushButton(proposal.PageIndex, proposal.SuggestedName,
                    bounds.Left, bounds.Bottom, bounds.Width, bounds.Height,
                    proposal.SuggestedValue!, action.Target!, proposal.SuggestedFontSize,
                    fieldMetadata: metadata, fieldOptions: fieldOptions,
                    appearanceStyle: proposal.SuggestedAppearanceStyle,
                    appearanceOptions: appearance);
                break;
            case PdfRecognizedPushButtonActionKind.ResetForm:
                editor.AddResetFormPushButton(proposal.PageIndex, proposal.SuggestedName,
                    bounds.Left, bounds.Bottom, bounds.Width, bounds.Height,
                    proposal.SuggestedValue!, action.Fields, action.ExcludeFields,
                    proposal.SuggestedFontSize, fieldMetadata: metadata,
                    fieldOptions: fieldOptions,
                    appearanceStyle: proposal.SuggestedAppearanceStyle,
                    appearanceOptions: appearance);
                break;
            case PdfRecognizedPushButtonActionKind.SubmitPdf:
                editor.AddSubmitPdfPushButton(proposal.PageIndex, proposal.SuggestedName,
                    bounds.Left, bounds.Bottom, bounds.Width, bounds.Height,
                    proposal.SuggestedValue!, action.Target!, action.Fields,
                    action.ExcludeFields, proposal.SuggestedFontSize,
                    fieldMetadata: metadata, fieldOptions: fieldOptions,
                    appearanceStyle: proposal.SuggestedAppearanceStyle,
                    appearanceOptions: appearance);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(proposal));
        }
    }

    private static bool CanAuthor(PdfFormFieldProposal proposal) => proposal.Kind switch
    {
        PdfRecognizedFieldKind.Text or PdfRecognizedFieldKind.CheckBox
            or PdfRecognizedFieldKind.Signature => true,
        PdfRecognizedFieldKind.RadioButton => proposal.SuggestedValue is not null,
        PdfRecognizedFieldKind.DropDown or PdfRecognizedFieldKind.EditableComboBox
            or PdfRecognizedFieldKind.ListBox => proposal.SuggestedOptions.Count > 0,
        PdfRecognizedFieldKind.PushButton => proposal.SuggestedValue is not null
            && proposal.SuggestedPushButtonAction is not null,
        _ => false
    };

    private PdfFormRecognitionReview Change(string id,
        Func<PdfFormFieldProposal, PdfFormFieldProposal> change)
    {
        int index = Array.IndexOf(_proposals, Find(id));
        PdfFormFieldProposal[] changed = (PdfFormFieldProposal[])_proposals.Clone();
        changed[index] = change(changed[index]);
        return new PdfFormRecognitionReview(changed);
    }

    private PdfFormFieldProposal[] SelectForLayout(
        IEnumerable<string> ids, int minimumCount)
    {
        ArgumentNullException.ThrowIfNull(ids);
        string[] selectedIds = [.. ids];
        if (selectedIds.Length < minimumCount)
            throw new ArgumentException(
                $"At least {minimumCount} form proposals must be selected.", nameof(ids));
        if (selectedIds.Any(string.IsNullOrWhiteSpace)
            || selectedIds.Distinct(StringComparer.Ordinal).Count() != selectedIds.Length)
            throw new ArgumentException(
                "Selected form proposal IDs must be nonempty and unique.", nameof(ids));
        PdfFormFieldProposal[] selected = [.. selectedIds.Select(Find)];
        if (selected.Select(item => item.PageIndex).Distinct().Count() != 1)
            throw new ArgumentException(
                "Form proposals can be aligned or distributed only on the same page.", nameof(ids));
        return selected;
    }

    private PdfFormRecognitionReview ReplaceBounds(
        Dictionary<string, PdfContentBounds> replacements) =>
        new(_proposals.Select(item => replacements.TryGetValue(item.Id, out PdfContentBounds bounds)
            ? item.Review(item.Status, bounds: bounds) : item));

    private PdfFormRecognitionReview ChangeMany(IEnumerable<string> ids,
        Func<PdfFormFieldProposal, PdfFormFieldProposal> change)
    {
        ArgumentNullException.ThrowIfNull(ids);
        string[] selected = [.. ids];
        if (selected.Length == 0)
            throw new ArgumentException("At least one form proposal must be selected.", nameof(ids));
        if (selected.Any(string.IsNullOrWhiteSpace)
            || selected.Distinct(StringComparer.Ordinal).Count() != selected.Length)
            throw new ArgumentException("Selected form proposal IDs must be nonempty and unique.", nameof(ids));
        var selectedIds = new HashSet<string>(selected, StringComparer.Ordinal);
        string? missing = selected.FirstOrDefault(id => !_proposals.Any(item =>
            string.Equals(item.Id, id, StringComparison.Ordinal)));
        if (missing is not null)
            throw new KeyNotFoundException($"Form proposal '{missing}' was not found.");
        return new PdfFormRecognitionReview(_proposals.Select(item =>
            selectedIds.Contains(item.Id) ? change(item) : item));
    }

    private PdfFormFieldProposal Find(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return _proposals.FirstOrDefault(item =>
            string.Equals(item.Id, id, StringComparison.Ordinal))
            ?? throw new KeyNotFoundException($"Form proposal '{id}' was not found.");
    }

    private sealed record PdfFormRecognitionJson(
        int Version, bool IsReadyToApply, bool CanAddFields, PdfFormFieldProposal[] Proposals);

    [JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
    [JsonSerializable(typeof(PdfFormRecognitionJson))]
    private sealed partial class PdfFormRecognitionCompactJsonContext : JsonSerializerContext;
}
