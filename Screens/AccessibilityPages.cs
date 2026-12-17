using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Diagnostics;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Objects;
using KillerPdf.Engine.Signing;
using KillerPDF.Services;

namespace KillerPDF.Screens
{
    /// <summary>The desktop's accessibility review: what is left to fix, how many, and for a missing language or
    /// description, a tap that asks for it and fixes it. Reading order and table headers are repairs of their own.</summary>
    internal sealed class AccessibilityPage : Page
    {
        private readonly StackPanel _list = new();
        private readonly TextBlock _count;
        private readonly bool _canRepair;

        internal AccessibilityPage(AppView app) : base(app)
        {
            var document = app.Reading!.File.Document;
            _canRepair = Marks.CanEdit(document);
            // A repair would change what was signed.
            try { _canRepair &= !PdfSignatureReader.Read(document).Any(s => s.IsSigned); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { _canRepair = false; }
            _count = K.Text("", 15, "TextBrush");
            _count.Margin = new(0, 8, 0, 4);
            var intro = K.Text(W["A11y_Intro"], 14, "MutedTextBrush");
            var limit = K.Text(W["A11y_Limit"], 13, "MutedTextBrush");
            limit.Margin = new(0, 12, 0, 0);
            var body = new StackPanel { Children = { intro, _count, _list } };
            if (_canRepair)
            {
                var order = K.Act("move", W["Repair_ReadingOrder"], () => StructureRepairs.ReadingOrder(App), "PrimaryBrush", words: true);
                var header = K.Act("table", W["Repair_TableHeader"], () => StructureRepairs.TableHeader(App), "PrimaryBrush", words: true);
                body.Children.Add(new StackPanel { Spacing = 4, Margin = new(0, 12, 0, 0), Children = { order, header } });
            }
            else body.Children.Add(K.Text(W["A11y_ReadOnly"], 14, "MutedTextBrush"));
            body.Children.Add(limit);
            Refresh();
            Child = Titled(W["DocumentTools_Accessibility"], body);
        }

        internal PdfAccessibilityReport Report { get; private set; } = null!;
        internal Task Changing { get; private set; } = Task.CompletedTask;

        private void Refresh()
        {
            Report = PdfAccessibilityInspector.Inspect(App.Reading!.File.Document);
            _list.Children.Clear();
            _count.Text = Report.Findings.Count == 0 ? W["A11y_Ready"] : string.Format(CultureInfo.CurrentCulture, W["A11y_Remaining"], Report.Findings.Count);
            foreach (var finding in Report.Findings)
            {
                string label = Explain(finding);
                if (!string.IsNullOrWhiteSpace(finding.FieldName)) label += " (" + finding.FieldName + ")";
                string? where = finding.PageIndex is int page ? W["AutoBookmarks_Page"] + " " + (page + 1).ToString(CultureInfo.CurrentCulture) : null;
                bool fixable = _canRepair && Supported(finding);
                if (!fixable) where = (where == null ? "" : where + " · ") + W["A11y_Manual"];
                var found = finding;
                _list.Children.Add(Line(label, where, null, fixable ? () => _ = Fix(found) : null));
            }
        }

        private string Explain(PdfAccessibilityFinding finding) => W[finding.Code switch
        {
            PdfAccessibilityFindingCode.MissingDocumentLanguage or PdfAccessibilityFindingCode.InvalidDocumentLanguage => "A11y_LanguageIssue",
            PdfAccessibilityFindingCode.MissingFigureAlternateDescription => "A11y_FigureIssue",
            PdfAccessibilityFindingCode.MissingLinkDescription => "A11y_LinkIssue",
            PdfAccessibilityFindingCode.MissingFormFieldDescription => "A11y_FieldIssue",
            PdfAccessibilityFindingCode.MissingTableHeader => "A11y_TableIssue",
            PdfAccessibilityFindingCode.DocumentNotMarked => "A11y_MarkedIssue",
            _ => "A11y_StructureIssue",
        }];

        private static bool Supported(PdfAccessibilityFinding finding) => finding.Code switch
        {
            PdfAccessibilityFindingCode.MissingDocumentLanguage or PdfAccessibilityFindingCode.InvalidDocumentLanguage => true,
            PdfAccessibilityFindingCode.MissingFigureAlternateDescription => finding.ObjectNumber.HasValue && finding.ObjectGeneration == 0,
            PdfAccessibilityFindingCode.MissingLinkDescription => finding.ObjectNumber.HasValue && finding.PageIndex.HasValue && finding.AnnotationIndex.HasValue,
            PdfAccessibilityFindingCode.MissingFormFieldDescription => finding.ObjectNumber.HasValue && !string.IsNullOrWhiteSpace(finding.FieldName),
            _ => false,
        };

        private async Task Fix(PdfAccessibilityFinding finding)
        {
            bool language = finding.Code is PdfAccessibilityFindingCode.MissingDocumentLanguage or PdfAccessibilityFindingCode.InvalidDocumentLanguage;
            string label = W[language ? "A11y_Language" : "Attachment_Description"];
            string? value = await Dialogs.Line(App, Explain(finding), "", W["A11y_Fix"], text => text.Trim().Length == 0 ? label : null);
            if (value == null) return;
            await Apply(finding, value.Trim());
        }

        /// <summary>Fixes one finding with the words given, as one change, and reads the document again.</summary>
        internal Task Apply(PdfAccessibilityFinding finding, string value)
        {
            if (App.Viewer is not { } viewer) return Task.CompletedTask;
            return Changing = Run();
            async Task Run()
            {
                await viewer.Change(file =>
                {
                    var document = file.Document;
                    return (finding.Code switch
                    {
                        PdfAccessibilityFindingCode.MissingDocumentLanguage or PdfAccessibilityFindingCode.InvalidDocumentLanguage =>
                            PdfAccessibilityRepair.ApplyDocumentLanguage(document, PdfAccessibilityRepair.PreviewDocumentLanguage(document, value)),
                        PdfAccessibilityFindingCode.MissingFigureAlternateDescription =>
                            PdfAccessibilityRepair.ApplyFigureAlternateDescription(document, PdfAccessibilityRepair.PreviewFigureAlternateDescription(document, finding.ObjectNumber!.Value, value)),
                        PdfAccessibilityFindingCode.MissingLinkDescription =>
                            PdfAccessibilityRepair.ApplyLinkDescription(document, PdfAccessibilityRepair.PreviewLinkDescription(document, finding.PageIndex!.Value, finding.AnnotationIndex!.Value, value)),
                        PdfAccessibilityFindingCode.MissingFormFieldDescription =>
                            PdfAccessibilityRepair.ApplyFormFieldDescription(document, PdfAccessibilityRepair.PreviewFormFieldDescription(document, finding.FieldName!, value)),
                        _ => throw new NotSupportedException(W["A11y_Manual"]),
                    }).Document.ToArray();
                });
                Refresh();
                App.Toast(W["A11y_Applied"]);
            }
        }
    }

    /// <summary>The desktop's reading order and table header repairs, which work on the structure tree.</summary>
    internal static class StructureRepairs
    {
        internal sealed record Node(int Number, string Role, string Label, int? Table, int[] Children);

        internal static void ReadingOrder(AppView app)
        {
            var w = app.Kit.W;
            var nodes = Read(app.Reading!.File.Document, w);
            var containers = nodes.Where(n => n.Children.Length > 1 && n.Children.Distinct().Count() == n.Children.Length
                && n.Children.All(c => nodes.Any(x => x.Number == c))).ToArray();
            if (containers.Length == 0) { app.Toast(w["Repair_NoChanges"]); return; }
            Dialogs.List(app, w["Repair_ReadingOrder"], containers.Select(parent => (parent.Label, (string?)null, false,
                (Action)(() => app.Show(new ReadingOrderPage(app, parent, [.. parent.Children.Select(c => nodes.First(n => n.Number == c))]))))));
        }

        internal static void TableHeader(AppView app)
        {
            var w = app.Kit.W;
            var document = app.Reading!.File.Document;
            var missing = PdfAccessibilityInspector.Inspect(document).Findings.Where(f => f.Code == PdfAccessibilityFindingCode.MissingTableHeader)
                .Select(f => f.ObjectNumber).ToHashSet();
            var cells = Read(document, w).Where(n => n.Role == "TD" && n.Table.HasValue && missing.Contains(n.Table)).ToArray();
            if (cells.Length == 0) { app.Toast(w["Repair_NoChanges"]); return; }
            Dialogs.List(app, w["Repair_TableHeader"], cells.Select(cell => (cell.Label, (string?)null, false, (Action)(() => Scope(cell)))));

            void Scope(Node cell)
            {
                (string Key, PdfAccessibilityTableHeaderScope Scope)[] scopes =
                    [("Repair_Row", PdfAccessibilityTableHeaderScope.Row), ("Repair_Column", PdfAccessibilityTableHeaderScope.Column), ("Repair_Both", PdfAccessibilityTableHeaderScope.Both)];
                Dialogs.List(app, w["Repair_TableHeader"], scopes.Select(s => (w[s.Key], (string?)null, false, (Action)(() =>
                    RepairPage.Show(app, w["Repair_TableHeader"] + ": " + cell.Label + " (" + w[s.Key] + ")",
                        doc => PdfAccessibilityRepair.ApplyTableHeader(doc, PdfAccessibilityRepair.PreviewTableHeader(doc, cell.Table!.Value, cell.Number, s.Scope)).Document.ToArray(),
                        accessibility: true)))));
            }
        }

        // The desktop's walk of the structure tree (Shell/AccessibilityRepairs.cs), with a label for each element
        // from its page, its text and its title.
        internal static List<Node> Read(PdfDocument document, Words w)
        {
            var nodes = new List<Node>();
            var seen = new HashSet<int>();
            if (!document.Trailer.TryGetValue(new PdfName("Root"u8), out var catalogValue)) return nodes;
            var catalog = catalogValue is PdfIndirectReference catalogReference ? document.Resolve(catalogReference) as PdfDictionary : catalogValue as PdfDictionary;
            if (catalog is null || !catalog.TryGetValue(new PdfName("StructTreeRoot"u8), out var root)) return nodes;
            var readingOrder = PdfAccessibilityReadingOrder.Read(document).Items;
            var pageText = new Dictionary<int, IReadOnlyList<PdfExtractedLetter>>();
            Visit(root, null, 0);
            return nodes;

            void Visit(PdfObject value, int? table, int depth)
            {
                if (depth >= 256) return;
                var reference = value as PdfIndirectReference;
                if (reference is not null)
                {
                    if (reference.Generation != 0 || !seen.Add(reference.ObjectNumber)) return;
                    value = document.Resolve(reference);
                }
                if (value is PdfArray array)
                {
                    foreach (var child in array) Visit(child, table, depth + 1);
                    return;
                }
                if (value is not PdfDictionary dictionary) return;
                dictionary.TryGetValue(new PdfName("S"u8), out var roleValue);
                // The tree root has no role and is not an element anyone reads.
                string? role = (roleValue as PdfName)?.ValueAsLatin1();
                if (role == "Table" && reference is not null) table = reference.ObjectNumber;
                dictionary.TryGetValue(new PdfName("K"u8), out var children);
                if (reference is not null && role is not null)
                {
                    string label = role + " " + (nodes.Count + 1);
                    var content = readingOrder.Where(item => item.StructureObjectNumber == reference.ObjectNumber).ToArray();
                    if (content.Length > 0)
                    {
                        label = w["AutoBookmarks_Page"] + " " + (content[0].PageIndex + 1) + ": " + label;
                        string excerpt = string.Concat(content.Select(item =>
                        {
                            if (!string.IsNullOrWhiteSpace(item.ActualText)) return item.ActualText;
                            if (item.MarkedContentId is not int mcid) return "";
                            if (!pageText.TryGetValue(item.PageIndex, out var letters))
                                pageText[item.PageIndex] = letters = new PdfPageContentReader(document).Read(item.PageIndex).Letters;
                            return string.Concat(letters.Where(letter => letter.MarkedContentId == mcid).Select(letter => letter.Value));
                        }));
                        if (!string.IsNullOrWhiteSpace(excerpt)) label += ": " + excerpt[..Math.Min(160, excerpt.Length)];
                    }
                    foreach (string key in new[] { "T", "ActualText", "Alt" })
                        if (dictionary.TryGetValue(new PdfName(System.Text.Encoding.ASCII.GetBytes(key)), out var text) && text is PdfString pdfText)
                        {
                            var bytes = pdfText.Bytes.Span;
                            string decoded = bytes.StartsWith(new byte[] { 0xfe, 0xff })
                                ? System.Text.Encoding.BigEndianUnicode.GetString(bytes[2..])
                                : System.Text.Encoding.Latin1.GetString(bytes);
                            if (!string.IsNullOrWhiteSpace(decoded)) { label += ": " + decoded; break; }
                        }
                    int[] childNumbers = children is PdfArray direct && direct.All(item => item is PdfIndirectReference { Generation: 0 })
                        ? [.. direct.Cast<PdfIndirectReference>().Select(item => item.ObjectNumber)] : [];
                    nodes.Add(new(reference.ObjectNumber, role, label, table, childNumbers));
                }
                if (children is not null) Visit(children, table, depth + 1);
            }
        }
    }

    /// <summary>The children of one structure element in the order they are read, each moved up or down by its
    /// buttons, then reviewed before and after as the desktop does.</summary>
    internal sealed class ReadingOrderPage : Page
    {
        private readonly StructureRepairs.Node _parent;
        private readonly List<StructureRepairs.Node> _order;
        private readonly StackPanel _list = new();

        internal ReadingOrderPage(AppView app, StructureRepairs.Node parent, IReadOnlyList<StructureRepairs.Node> children) : base(app)
        {
            _parent = parent;
            _order = [.. children];
            var head = K.Text(parent.Label, 14, "MutedTextBrush");
            head.Margin = new(0, 4, 0, 8);
            Fill();
            Child = Titled(W["Repair_ReadingOrder"], new StackPanel { Children = { head, _list } }, K.Act("tick", W["Repair_Apply"], Review));
        }

        internal IReadOnlyList<int> Order => [.. _order.Select(n => n.Number)];

        internal void Move(int at, int by)
        {
            int to = at + by;
            if (to < 0 || to >= _order.Count) return;
            (_order[at], _order[to]) = (_order[to], _order[at]);
            Fill();
        }

        private void Fill()
        {
            _list.Children.Clear();
            for (int i = 0; i < _order.Count; i++)
            {
                int at = i;
                var up = K.IconButton("up", W["Repair_ReadingOrder"] + " " + (at + 1).ToString(CultureInfo.CurrentCulture), () => Move(at, -1), 17);
                var down = K.IconButton("down", W["Repair_ReadingOrder"] + " " + (at + 1).ToString(CultureInfo.CurrentCulture), () => Move(at, 1), 17);
                (up.IsEnabled, down.IsEnabled) = (at > 0, at < _order.Count - 1);
                var buttons = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Children = { up, down } };
                _list.Children.Add(Line((at + 1).ToString(CultureInfo.CurrentCulture) + ". " + _order[at].Label, null, buttons));
            }
        }

        internal void Review()
        {
            int[] order = [.. Order];
            if (order.SequenceEqual(_parent.Children)) { App.Toast(W["Repair_NoChanges"]); return; }
            string description = W["Repair_ReadingOrder"] + ": " + _parent.Label + "\n"
                + string.Join("\n", _order.Select((n, i) => (i + 1).ToString(CultureInfo.CurrentCulture) + ". " + n.Label));
            int parent = _parent.Number;
            App.Close(this);
            RepairPage.Show(App, description, doc => PdfAccessibilityRepair.ApplyReadingOrder(doc, PdfAccessibilityRepair.PreviewReadingOrder(doc, parent, order)).Document.ToArray(), accessibility: true);
        }
    }
}
