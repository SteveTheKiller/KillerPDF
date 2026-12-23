using Avalonia;
using Avalonia.Media;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;
using KillerPdf.Engine.Fonts;

namespace KillerPDF.Screens
{
    /// <summary>What a finger makes on a page. None reads, and touching a mark or a field opens it.</summary>
    // Public because the tests' theories take it.
    public enum Tool { None, Draw, Highlight, Underline, Strike, Line, Box, Ellipse, TextBox, Note, Eraser }

    /// <summary>How a mark looks when it is made.</summary>
    internal sealed record Pen(Color Color, double Width, double Opacity = 1);

    /// <summary>
    /// Marks and filled-in fields, written into the file as the desktop writes them: each change is added to
    /// the end of the file as an update of its own, which leaves what was there before, signatures too, as it
    /// was. A place on a page is given as parts of the page's width and height as it is shown, from its top
    /// left corner, and turned here into the page's own places.
    /// </summary>
    internal static class Marks
    {
        // ---- Places ----

        /// <summary>The page's own place for a place on the page as it is shown.</summary>
        internal static PdfPoint ToPage(PdfPageInformation page, Point shown)
        {
            double x = Math.Clamp(shown.X, 0, 1), y = Math.Clamp(shown.Y, 0, 1);
            // The page is shown turned clockwise by its rotation. Undone, from its lower left corner.
            var (across, up) = page.Rotation switch
            {
                90 => (y, x),
                180 => (1 - x, y),
                270 => (1 - y, 1 - x),
                _ => (x, 1 - y),
            };
            return new(page.Left + across * page.Width, page.Bottom + up * page.Height);
        }

        /// <summary>Where a place of the page is shown, the other way around.</summary>
        internal static Point ToShown(PdfPageInformation page, double x, double y)
        {
            double across = (x - page.Left) / page.Width, up = (y - page.Bottom) / page.Height;
            return page.Rotation switch
            {
                90 => new(up, across),
                180 => new(1 - across, up),
                270 => new(1 - up, 1 - across),
                _ => new(across, 1 - up),
            };
        }

        internal static Rect ToShown(PdfPageInformation page, PdfContentBounds bounds)
        {
            var a = ToShown(page, bounds.Left, bounds.Bottom);
            var b = ToShown(page, bounds.Right, bounds.Top);
            return new Rect(a, b).Normalize();
        }

        /// <summary>Where words, pictures and found text are shown. The page's content is measured from the corner
        /// of its shown part, not from the corner of the sheet as marks are.</summary>
        internal static Rect ContentToShown(PdfPageInformation page, PdfContentBounds bounds) =>
            ToShown(page, new PdfContentBounds(bounds.Left + page.Left, bounds.Bottom + page.Bottom, bounds.Right + page.Left, bounds.Top + page.Bottom));

        // A box between two shown places, in the page's own places, with its lower left corner first.
        private static (double X, double Y, double Width, double Height) Box(PdfPageInformation page, Point a, Point b)
        {
            PdfPoint one = ToPage(page, a), two = ToPage(page, b);
            double x = Math.Min(one.X, two.X), y = Math.Min(one.Y, two.Y);
            return (x, y, Math.Max(1, Math.Abs(one.X - two.X)), Math.Max(1, Math.Abs(one.Y - two.Y)));
        }

        private static PdfRgbColor Rgb(Color c) => new(c.R / 255.0, c.G / 255.0, c.B / 255.0);

        // ---- What may be done ----

        /// <summary>Marks may be added and taken off: the file is not locked against it.</summary>
        internal static bool CanMark(PdfDocument document) =>
            Allowed(document, p => p.AllowAnnotationModification)
            && Certified(document) is null or PdfSignatureCertificationPermission.FormFillingSignaturesAndAnnotations;

        /// <summary>Fields may be filled in. A file that lets marks be added lets that too.</summary>
        internal static bool CanFill(PdfDocument document) =>
            Allowed(document, p => p.AllowFormFilling || p.AllowAnnotationModification)
            && Certified(document) != PdfSignatureCertificationPermission.NoChanges;

        /// <summary>Pages may be turned, moved, added and taken out. A certified file allows no change to its
        /// pages at all, whatever it allows for marks.</summary>
        internal static bool CanArrange(PdfDocument document) =>
            Allowed(document, p => p.AllowDocumentAssembly) && Certified(document) is null;

        /// <summary>The document's own details may be changed. A certified file allows that no more than a page change.</summary>
        internal static bool CanEdit(PdfDocument document) =>
            Allowed(document, p => p.AllowDocumentModification) && Certified(document) is null;

        /// <summary>Opened with a password that is bound by limits its author set, which only the owner's
        /// password lifts.</summary>
        internal static bool IsLimited(PdfDocument document) =>
            document.PasswordAuthenticationRole == KillerPdf.Engine.Security.PdfPasswordAuthenticationRole.User
            && document.DeclaredPermissions is not { DeclaresLimits: false };

        // Android's print service has no low quality, so a file that allows only that is printed as it is,
        // as most readers do.
        internal static bool CanPrint(PdfDocument document) =>
            Allowed(document, p => p.AllowLowQualityPrinting || p.AllowHighQualityPrinting);

        // Only the password for reading is bound by what the author allowed.
        private static bool Allowed(PdfDocument document, Func<KillerPdf.Engine.Security.PdfDocumentPermissions, bool> what) =>
            document.PasswordAuthenticationRole != KillerPdf.Engine.Security.PdfPasswordAuthenticationRole.User
            || document.DeclaredPermissions is { } permissions && what(permissions);

        private static PdfSignatureCertificationPermission? Certified(PdfDocument document)
        {
            try { return KillerPdf.Engine.Signing.PdfSignatureReader.ReadCertificationPermission(document); }
            // A signature that cannot be read is no permission to change the file.
            catch (Exception ex) when (ex is not OutOfMemoryException) { return PdfSignatureCertificationPermission.NoChanges; }
        }

        // ---- New marks ----

        /// <summary>The file with a new mark that is drawn between places, or along them.</summary>
        internal static byte[] Add(PdfFile file, int index, Tool tool, IReadOnlyList<Point> path, Pen pen)
        {
            var page = file.Info[index];
            var editor = new PdfIncrementalAnnotationEditor(file.Document);
            Point first = path[0], last = path[^1];
            var color = Rgb(pen.Color);
            // A width on the screen is in points of the page as wide as the screen shows it.
            double width = Math.Max(0.5, pen.Width);
            switch (tool)
            {
                case Tool.Draw:
                    editor.AddInk(index, [.. path.Select(p => ToPage(page, p))], color, width, pen.Opacity);
                    break;
                case Tool.Line:
                    editor.AddLine(index, ToPage(page, first), ToPage(page, last), color, width, pen.Opacity);
                    break;
                case Tool.Box:
                case Tool.Ellipse:
                {
                    var (x, y, w, h) = Box(page, first, last);
                    if (tool == Tool.Box) editor.AddRectangle(index, x, y, w, h, color, null, width, pen.Opacity);
                    else editor.AddEllipse(index, x, y, w, h, color, null, width, pen.Opacity);
                    break;
                }
                case Tool.Highlight:
                case Tool.Underline:
                case Tool.Strike:
                {
                    var (x, y, w, h) = Box(page, first, last);
                    if (tool == Tool.Highlight) editor.AddHighlight(index, x, y, w, h, color: color, opacity: pen.Opacity);
                    else if (tool == Tool.Underline) editor.AddUnderline(index, x, y, w, h, color: color, opacity: pen.Opacity);
                    else editor.AddStrikeOut(index, x, y, w, h, color: color, opacity: pen.Opacity);
                    break;
                }
                default: throw new ArgumentOutOfRangeException(nameof(tool));
            }
            return editor.Build();
        }

        /// <summary>The name new comments and replies are saved with, or null for none, which is how the app starts:
        /// a phone has no user name to take.</summary>
        internal static string? NameOnComments => Services.CommentName.Resolve(Services.CommentName.Own, Settings.Get(Services.CommentName.OwnSetting), null);

        /// <summary>The file with a comment at a place: a note that opens to its text.</summary>
        internal static byte[] Note(PdfFile file, int index, Point at, string text, Color color, string? author = null)
        {
            var place = ToPage(file.Info[index], at);
            return new PdfIncrementalAnnotationEditor(file.Document).AddTextNote(index, place.X, place.Y - 24, text, Rgb(color),
                annotationMetadata: author == null ? null : new KillerPdf.Engine.Authoring.PdfAnnotationMetadata { Author = author }).Build();
        }

        /// <summary>The file with words written on the page from a place, in a font that has every letter.</summary>
        internal static byte[] Text(PdfFile file, int index, Point at, string text, Color color, TrueTypeFont font, double size = 14)
        {
            var page = file.Info[index];
            var place = ToPage(page, at);
            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            double longest = lines.Max(l => Measure(font, l, size));
            double width = Math.Min(longest + 8, Math.Max(40, page.Left + page.Width - place.X));
            double height = lines.Length * size * 1.25 + 6;
            // Just the words, with no frame around them, as the desktop writes a text box.
            return new PdfIncrementalAnnotationEditor(file.Document)
                .AddFreeText(index, place.X, place.Y - height, width, height, text, font, size, Rgb(color), borderWidth: 0)
                .Build();
        }

        private static double Measure(TrueTypeFont font, string text, double size) =>
            text.EnumerateRunes().Sum(r => font.GetPdfAdvanceWidth(font.GetGlyphId(r.Value))) * size / 1000;

        // ---- Marks that are there ----

        /// <summary>Form fields and links are part of the document, and a mark's popup belongs to the mark.</summary>
        internal static bool IsMark(PdfCommentInfo mark) => mark.Subtype is not ("Widget" or "Link" or "Popup");

        /// <summary>The link under a place, or null. It is as easy to hit as a thin mark.</summary>
        internal static PdfLinkInfo? LinkAt(PdfFile file, int index, Point at, double slop)
        {
            try
            {
                var page = file.Info[index];
                return PdfLinkReader.ReadPage(file.Document, index).FirstOrDefault(l => (l.DestinationPageIndex.HasValue || l.Uri != null)
                    && ToShown(page, new PdfContentBounds(l.Left, l.Bottom, l.Right, l.Top)).Inflate(slop).Contains(at));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
        }

        /// <summary>The marks on a page, the last drawn first, as they are shown.</summary>
        internal static IReadOnlyList<(PdfCommentInfo Mark, Rect Shown)> On(PdfFile file, int index)
        {
            try
            {
                var page = file.Info[index];
                return [.. PdfCommentReader.Read(file.Document, includeMarkupWithoutText: true)
                    .Where(m => m.PageIndex == index && m.Bounds is { } && IsMark(m))
                    .Select(m => (m, ToShown(page, m.Bounds!.Value)))
                    .Reverse()];
            }
            // Marks that cannot be read cannot be touched either, and the page still reads.
            catch (Exception ex) when (ex is not OutOfMemoryException) { return []; }
        }

        /// <summary>The mark under a place, or null. A thin mark is easier to hit than it is wide.</summary>
        internal static PdfCommentInfo? At(PdfFile file, int index, Point at, double slop) =>
            On(file, index).FirstOrDefault(m => m.Shown.Inflate(slop).Contains(at)).Mark;

        internal static byte[] Remove(PdfFile file, IReadOnlyList<PdfCommentInfo> marks)
        {
            var editor = new PdfIncrementalAnnotationEditor(file.Document);
            foreach (var mark in marks) editor.RemoveAnnotationAt(mark.PageIndex, mark.AnnotationIndex);
            // As on Windows: what was taken out must not stay readable in an earlier revision of the file.
            return KillerPdf.Engine.Writing.PdfRevisionConsolidation.Consolidate(editor.Build());
        }

        /// <summary>Takes out the comment a mark belongs to, with its marks on other pages.</summary>
        internal static byte[] RemoveComment(PdfFile file, PdfCommentInfo mark) => Remove(file, Whole(file, mark));

        /// <summary>Gives the comment a mark belongs to a new text, on every page it is on. The author is for a mark
        /// that has neither text nor a name yet.</summary>
        internal static byte[] Comment(PdfFile file, PdfCommentInfo mark, string text, string? author = null)
        {
            var editor = new PdfIncrementalAnnotationEditor(file.Document);
            foreach (var part in Whole(file, mark))
            {
                editor.SetAnnotationContentsAt(part.PageIndex, part.AnnotationIndex, text.Length == 0 ? null : text);
                if (author != null && text.Length > 0 && string.IsNullOrWhiteSpace(part.Contents) && string.IsNullOrWhiteSpace(part.Author))
                    editor.SetAnnotationAuthorAt(part.PageIndex, part.AnnotationIndex, author);
            }
            return KillerPdf.Engine.Writing.PdfRevisionConsolidation.Consolidate(editor.Build());
        }

        private static IReadOnlyList<PdfCommentInfo> Whole(PdfFile file, PdfCommentInfo mark) =>
            Services.CommentParts.Of(PdfCommentReader.ReadThreads(file.Document), mark);

        /// <summary>A reply to a comment, as a note on the same page that the PDF links to it.</summary>
        internal static byte[] Reply(PdfFile file, PdfCommentInfo to, string text, string? author = null)
        {
            double height = file.Pages[to.PageIndex].Height;
            var now = DateTimeOffset.Now;
            return new PdfIncrementalAnnotationEditor(file.Document).AddTextNote(to.PageIndex, 24, Math.Max(0, height - 48), text,
                annotationMetadata: new KillerPdf.Engine.Authoring.PdfAnnotationMetadata { Author = author, CreationDate = now, ModificationDate = now },
                name: "killerpdf-" + Guid.NewGuid().ToString("N"), inReplyTo: to.Name).Build();
        }

        // ---- Fields ----

        /// <summary>The field under a place on a page, or null.</summary>
        internal static PdfFormWidgetInfo? FieldAt(PdfFile file, int index, Point at)
        {
            try
            {
                var page = file.Info[index];
                return PdfFormWidgetReader.ReadPage(file.Document, index).LastOrDefault(w =>
                    ToShown(page, new PdfContentBounds(w.Left, w.Bottom, w.Right, w.Top)).Contains(at));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
        }

        /// <summary>Whether a field is there to be signed: a signature field, or a text field whose name says
        /// so. One that a certificate already signed is not signed again.</summary>
        internal static Services.FormFillRole ToSign(PdfFile file, PdfFormWidgetInfo field)
        {
            if (field.FieldKind == PdfFormFieldKind.Signature)
            {
                try
                {
                    return KillerPdf.Engine.Signing.PdfSignatureReader.Read(file.Document).Any(s => s.IsSigned && s.FieldName == field.FieldName)
                        ? Services.FormFillRole.None : Services.FormFillRole.Signature;
                }
                catch (Exception ex) when (ex is not OutOfMemoryException) { return Services.FormFillRole.None; }
            }
            return field.FieldKind == PdfFormFieldKind.Text && Services.FormFillRoles.OfName(field.FieldName) is var role
                && role is Services.FormFillRole.Signature or Services.FormFillRole.Initials ? role : Services.FormFillRole.None;
        }

        /// <summary>The largest box of a shape in the middle of a field, with two points left free around it.</summary>
        internal static Rect InField(PdfFile file, PdfFormWidgetInfo field, double across, double down)
        {
            var page = file.Pages[field.PageIndex];
            var box = ToShown(file.Info[field.PageIndex], new PdfContentBounds(field.Left, field.Bottom, field.Right, field.Top));
            double w = box.Width * page.Width, h = box.Height * page.Height;
            double scale = Math.Min((w - 4) / across, (h - 4) / down);
            if (scale <= 0) scale = Math.Min(w / across, h / down);
            (w, h) = (across * scale / page.Width, down * scale / page.Height);
            return new Rect(box.Center.X - w / 2, box.Center.Y - h / 2, w, h);
        }

        /// <summary>A field that only shows what is in it.</summary>
        internal static bool IsReadOnly(PdfFormWidgetInfo field) => (field.Flags & 1) != 0;

        internal static byte[] Fill(PdfFile file, PdfFormWidgetInfo field, string value, Func<string, TrueTypeFont?> font)
        {
            var editor = new PdfIncrementalPageEditor(file.Document);
            // Letters past Latin-1 need a font of their own in the file. The ones before it have one already.
            var face = value.Any(c => c > 0xFF) ? font(value) ?? throw new InvalidOperationException("No font has these letters.") : null;
            if (field.FieldKind == PdfFormFieldKind.Choice) editor.SetChoiceFieldValue(field.FieldName, value, face);
            else editor.SetTextFieldValue(field.FieldName, value, face);
            return Totals(editor.Build());
        }

        /// <summary>The file with its calculated fields worked out again, as the desktop does when a value changes.
        /// Only the engine's own safe set of calculations runs. A form it cannot work out keeps what it holds.</summary>
        internal static byte[] Totals(byte[] bytes)
        {
            try
            {
                var document = PdfDocument.Open(bytes);
                if (PdfFormCalculation.ReadScripts(document).Count == 0) return bytes;
                var values = PdfFormCalculation.ReadValues(document);
                var editor = new PdfIncrementalPageEditor(document);
                bool changed = false;
                foreach (var entry in PdfFormCalculation.Evaluate(document, values).Fields)
                {
                    if (entry.Status != PdfFormScriptStatus.Evaluated || !values.TryGetValue(entry.FieldName, out string? was) || was == entry.Value) continue;
                    editor.SetTextFieldValue(entry.FieldName, entry.Value);
                    changed = true;
                }
                return changed ? editor.Build() : bytes;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { return bytes; }
        }

        internal static byte[] Tick(PdfFile file, PdfFormWidgetInfo field)
        {
            var editor = new PdfIncrementalPageEditor(file.Document);
            bool isOn = field.Value.Length > 0 && field.Value != "Off" && field.Value == field.OnValue;
            // A radio button is turned on by touching it. Only another one of its group turns it off.
            // The reader gives a button's name as the file writes it, with a slash in front, and the editor takes it without.
            if (IsRadio(field)) editor.SetRadioButtonValue(field.FieldName, field.OnValue.TrimStart('/'));
            else editor.SetCheckBoxValue(field.FieldName, !isOn);
            return Totals(editor.Build());
        }

        // The field flags of ISO 32000-1, table 226.
        internal static bool IsRadio(PdfFormWidgetInfo field) => field.FieldKind == PdfFormFieldKind.Button && (field.Flags & (1 << 15)) != 0;
        internal static bool IsPushButton(PdfFormWidgetInfo field) => field.FieldKind == PdfFormFieldKind.Button && (field.Flags & (1 << 16)) != 0;

        // ---- Fonts ----

        /// <summary>The first of the system's fonts that has every letter of the text, or null.</summary>
        internal static TrueTypeFont? FontFor(IReadOnlyList<string> files, string text)
        {
            var letters = text.Where(c => !char.IsWhiteSpace(c) && !char.IsSurrogate(c)).Distinct().ToArray();
            foreach (string path in files)
            {
                TrueTypeFont font;
                try { font = Loaded.TryGetValue(path, out var kept) ? kept : Loaded[path] = TrueTypeFont.Load(File.ReadAllBytes(path)); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { continue; }
                if (font.EmbeddingAllowed && letters.All(c => font.GetGlyphId(c) != 0)) return font;
            }
            return null;
        }

        private static readonly Dictionary<string, TrueTypeFont> Loaded = [];
    }
}
