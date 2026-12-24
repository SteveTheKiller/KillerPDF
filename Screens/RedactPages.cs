using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;
using KillerPdf.Engine.Security;
using KillerPdf.Engine.Writing;
using KillerPDF.Services;

namespace KillerPDF.Screens
{
    /// <summary>Redaction as the Windows app does it: areas are marked first, kept in the file as redaction marks
    /// any reader shows, and everything under them is taken out for good only when the marks are applied.</summary>
    internal static class Redacting
    {
        /// <summary>What new marks are filled with, and the words drawn in them, kept while the app is open.</summary>
        internal static Color Fill = Colors.Black;
        internal static string Overlay = "";

        internal static IReadOnlyList<PdfRedactionMarkInfo> Marks(PdfFile file)
        {
            try { return PdfRedactionMarkReader.Read(file.Document); }
            catch (Exception ex) when (ex is FormatException or InvalidOperationException or NotSupportedException) { return []; }
        }

        /// <summary>A part of a page as it is shown, from its top left, as an area on the page itself.</summary>
        internal static PdfContentBounds Area(PdfPageInformation page, Rect part)
        {
            var a = global::KillerPDF.Screens.Marks.ToPage(page, part.TopLeft);
            var b = global::KillerPDF.Screens.Marks.ToPage(page, part.BottomRight);
            return new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
        }

        /// <summary>The whole of a page as it is shown.</summary>
        internal static PdfContentBounds Whole(PdfPageInformation page) => new(page.Left, page.Bottom, page.Left + page.Width, page.Bottom + page.Height);

        /// <summary>Marks for areas on the page itself, in the fill and with the words new marks get.</summary>
        internal static byte[]? Mark(PdfFile file, IEnumerable<(int Page, PdfContentBounds Area)> areas)
        {
            var editor = new PdfIncrementalAnnotationEditor(file.Document);
            var fill = new PdfRgbColor(Fill.R / 255d, Fill.G / 255d, Fill.B / 255d);
            string? overlay = string.IsNullOrWhiteSpace(Overlay) ? null : Overlay.Trim();
            bool any = false;
            foreach (var (page, area) in areas)
            {
                if (area.Width <= 0 || area.Height <= 0) continue;
                editor.AddRedactionMark(page,
                    [new PdfTextQuad(new PdfPoint(area.Left, area.Top), new PdfPoint(area.Right, area.Top), new PdfPoint(area.Left, area.Bottom), new PdfPoint(area.Right, area.Bottom))],
                    fillColor: fill, overlayText: overlay);
                any = true;
            }
            return any ? editor.Build() : null;
        }

        /// <summary>The file with every mark taken off and nothing else changed.</summary>
        internal static byte[]? Clear(PdfFile file)
        {
            var marks = Marks(file);
            if (marks.Count == 0) return null;
            var editor = new PdfIncrementalAnnotationEditor(file.Document);
            foreach (var mark in marks) editor.RemoveAnnotationAt(mark.PageIndex, mark.AnnotationIndex);
            return editor.Build();
        }

        /// <summary>The marks as the areas to take out, measured from the corner of the part of each page that is
        /// shown, as the redaction reads them.</summary>
        internal static List<PdfRedactionRegion> Regions(PdfFile file)
        {
            var regions = new List<PdfRedactionRegion>();
            foreach (var mark in Marks(file))
            {
                if (mark.PageIndex < 0 || mark.PageIndex >= file.Info.Count) continue;
                var page = file.Info[mark.PageIndex];
                string? overlay = string.IsNullOrWhiteSpace(mark.OverlayText) || !PdfContentRedaction.SupportsOverlayText(mark.OverlayText) ? null : mark.OverlayText.Trim();
                foreach (var area in mark.Areas)
                    regions.Add(new PdfRedactionRegion(mark.PageIndex,
                        new PdfContentBounds(area.Left - page.Left, area.Bottom - page.Bottom, area.Right - page.Left, area.Top - page.Bottom), OverlayText: overlay)
                    { FillColor = mark.FillColor });
            }
            return regions;
        }

        /// <summary>The pages that can only be redacted by turning them into a picture.</summary>
        internal static IReadOnlyList<PdfRedactionPageAnalysis> PicturePages(PdfFile file, List<PdfRedactionRegion> regions, bool removeOnly = false) =>
            RasterReasons.Pages(PdfContentRedaction.Analyze(Plain(file, out _), regions, removeOnly));

        /// <summary>The question about those pages: their numbers, and what is in the way on them.</summary>
        internal static string Question(Words words, string key, IReadOnlyList<PdfRedactionPageAnalysis> pages, IFormatProvider region) =>
            words.Of(key, string.Join(", ", pages.Select(page => (page.PageIndex + 1).ToString(region))),
                RasterReasons.Lines(pages, why => words[why["Str_".Length..]]));

        /// <summary>Everything under the marks taken out. One that is encrypted is redacted plain and encrypted
        /// again under the same key, so its password and limits come through.</summary>
        internal static (byte[] Bytes, PdfContentRedactionResult Result) Apply(PdfFile file, List<PdfRedactionRegion> regions, IReadOnlyCollection<int> pictures,
            bool removeOnly = false)
        {
            var document = Plain(file, out var key);
            var result = PdfContentRedaction.Apply(document, regions, new PdfContentRedactionOptions
            {
                ApprovedRasterPages = pictures,
                AllowSignatureInvalidation = true,
                RemoveOnly = removeOnly,
                ClearDocumentMetadata = !removeOnly,
            });
            byte[] bytes = result.Document.ToArray();
            return (key == null ? bytes : PdfDocumentEncryptionWriter.EncryptUnder(PdfDocument.Open(bytes), key), result);
        }

        /// <summary>The file without the hidden information chosen, encrypted again under its own key if it was.</summary>
        internal static byte[] Clean(PdfFile file, PdfEngineIntegration.SanitizeChoices choices)
        {
            byte[] bytes = PdfEngineIntegration.Sanitize(PlainBytes(file, out var key), choices).Data.ToArray();
            return key == null ? bytes : PdfDocumentEncryptionWriter.EncryptUnder(PdfDocument.Open(bytes), key);
        }

        /// <summary>The words searched for and redacted that are still somewhere in the file, or an empty string.</summary>
        internal static string Surviving(PdfFile file, IReadOnlyCollection<string> terms) =>
            terms.Count == 0 ? "" : PdfEngineIntegration.SurvivingWords(PlainBytes(file, out _), terms);

        /// <summary>The file's document read plain, with the key that encrypts it again, or null when it is not
        /// encrypted.</summary>
        internal static PdfDocument Plain(PdfFile file, out PdfEncryptionSnapshot? key)
        {
            byte[] bytes = PlainBytes(file, out key);
            return key == null ? file.Document : PdfDocument.Open(bytes);
        }

        private static byte[] PlainBytes(PdfFile file, out PdfEncryptionSnapshot? key)
        {
            var document = file.Document;
            key = document.IsEncrypted ? document.CaptureEncryption() : null;
            return key == null ? file.Bytes
                : PdfDocumentWriter.Write(document, new PdfDocumentWriteOptions { RemoveEncryption = true, ForRestrictedViewing = true, AllowSignatureInvalidation = true });
        }
    }

    /// <summary>Redact: marks areas, words or whole pages, sets how the marks look, and takes out everything under
    /// them once they are right.</summary>
    internal sealed class RedactPage : Page
    {
        private static readonly (uint Argb, string Key)[] Fills =
            [(0xFF000000, "Color_Black"), (0xFFFFFFFF, "Color_White"), (0xFF888888, "Phone_Gray"), (0xFFC62828, "Color_Red")];
        private readonly TextBlock _count = new() { FontSize = 15, TextWrapping = TextWrapping.Wrap };
        private readonly TextBox _overlay;
        private readonly TextBlock _wrong;
        private readonly Control _clear;

        internal RedactPage(AppView app) : base(app)
        {
            _count.Foreground = K.P["TextBrush"];
            _wrong = Dialogs.Wrong(K);
            _overlay = K.Box("");
            _overlay.Text = Redacting.Overlay;
            Avalonia.Automation.AutomationProperties.SetName(_overlay, W["RedactProps_Overlay"]);
            _overlay.TextChanged += (_, _) => Redacting.Overlay = _overlay.Text ?? "";
            var overlay = K.Field(_overlay);
            overlay.Margin = new(0, 6, 0, 0);
            _clear = K.Row(W["Redact_Clear"], Clear, "trash", hint: W["Redact_ClearTip"]);
            // In words: it takes things out for good, and an icon alone would leave somebody guessing.
            var apply = K.Primary("redact", W["Redact_Apply"], () => _ = Apply(), words: true);
            apply.Margin = new(0, 16, 0, 0);
            var tip = K.Text(W["Redact_ApplyTip"], 13, "DimTextBrush");
            tip.Margin = new(0, 6, 0, 0);
            var hint = K.Text(W["RedactProps_Hint"], 13, "DimTextBrush");
            hint.Margin = new(0, 6, 0, 0);
            var body = new StackPanel
            {
                Children =
                {
                    _count,
                    K.Row(W["Phone_RedactArea"], Area, "crop"),
                    K.Row(W.Short("Redact_Find"), () => App.Show(new RedactFindPage(App), Changed), "search", hint: W["Redact_FindTip"]),
                    K.Row(W["Redact_MarkPages"], () => App.Show(new RedactPagesPage(App), Changed), "pages", hint: W["Redact_MarkPagesTip"]),
                    _clear,
                    Label("RedactProps_Fill"),
                    Tiles([.. Fills.Select(f => (W[f.Key], Color.FromUInt32(f.Argb)))], () => Redacting.Fill, c => Redacting.Fill = c),
                    Label("RedactProps_Overlay"), overlay, hint,
                    _wrong, apply, tip,
                },
            };
            Child = Titled(W["Lbl_Redact"], body);
            Count();
        }

        /// <summary>Done when the last change asked for here is in the file.</summary>
        internal Task Working { get; private set; } = Task.CompletedTask;

        private void Count()
        {
            if (App.Reading is not { } reading) return;
            var marks = Redacting.Marks(reading.File);
            int areas = marks.Sum(m => m.Areas.Count), pages = marks.Select(m => m.PageIndex).Distinct().Count();
            _count.Text = areas == 0 ? W["Redact_NoMarks"] : W.Counted("Redact_Count", pages, areas, pages);
            _clear.IsVisible = areas > 0;
        }

        // Back from marking: once the marks are in the file, how many there are now.
        private void Changed() => Dispatcher.UIThread.Post(async () =>
        {
            if (App.Viewer is { } viewer) await viewer.Marking;
            Count();
        });

        private bool OverlayFits()
        {
            if (string.IsNullOrWhiteSpace(Redacting.Overlay) || PdfContentRedaction.SupportsOverlayText(Redacting.Overlay.Trim())) { _wrong.IsVisible = false; return true; }
            _wrong.Say(W["RedactProps_Unsupported"]);
            return false;
        }

        private void Area()
        {
            if (!OverlayFits()) return;
            var face = new Border { Background = new SolidColorBrush(Redacting.Fill, 0.55) };
            var place = new PlacePage(App, W["Phone_RedactArea"], face, 0, 0.5,
                (file, page, part) => Redacting.Mark(file, [(page, Redacting.Area(file.Info[page], part))]) ?? file.Bytes);
            App.Show(place, Changed);
        }

        private void Clear()
        {
            if (App.Viewer is not { } viewer) return;
            App.Reading?.RedactWords.Clear();
            Working = viewer.Change(Redacting.Clear);
            Changed();
        }

        private async Task Apply()
        {
            if (App.Viewer is not { } viewer || App.Reading is not { } reading) return;
            await viewer.Marking;
            var file = reading.File;
            var regions = Redacting.Regions(file);
            if (regions.Count == 0) { _wrong.Say(W["Redact_NothingApplied"]); return; }
            if (!await Dialogs.Ask(App, W["Redact_Apply"], W["Redact_ApplyTip"], "redact", W["Redact_Apply"])) return;
            try
            {
                var pictures = await Task.Run(() => Redacting.PicturePages(file, regions));
                if (pictures.Count > 0 && !await Dialogs.Ask(App, W["Redact_Apply"],
                        Redacting.Question(W, "Redact_RasterPrompt", pictures, App.Host.Region), "redact", W["Redact_ConvertAll"]))
                    return;
                var (bytes, result) = await Task.Run(() => Redacting.Apply(file, regions, [.. pictures.Select(page => page.PageIndex)]));
                var unread = result.PagesWithUnreadImages;
                if (unread.Count > 0 && !await Dialogs.Ask(App, W["Redact_Apply"],
                        W.Of(unread.Count == 1 ? "Redact_UnreadImage" : "Redact_UnreadImages", string.Join(", ", unread.Select(p => (p + 1).ToString(App.Host.Region)))), "redact", W["Btn_OK"]))
                    return;
                // The redaction was made from this file; a file changed in the meantime is left alone.
                Working = viewer.Change(now => ReferenceEquals(now, file) ? bytes : null);
                await Working;
                int areas = regions.Count, pages = regions.Select(r => r.PageIndex).Distinct().Count();
                string done = pictures.Count == 0 ? W.Counted("Redacted", pages, areas, pages) : W.Counted("RedactedRaster", pages, areas, pages, pictures.Count);
                App.Close(this);
                if (ReferenceEquals(reading.File, file)) { App.Toast(W["Redact_NothingApplied"]); return; }
                App.EndToast();
                App.Show(new RedactFinishPage(App, done));
            }
            catch (Exception ex) when (ex is FormatException or InvalidOperationException or NotSupportedException or ArgumentException)
            {
                App.Host.Log(ex);
                _wrong.Say(ex is PdfRedactionVerificationException ? W.Of("Redact_Failed", W["Redact_VerifyFailed"]) : W.Of("Redact_Failed", ex.Message));
            }
        }
    }

    /// <summary>Finish redaction, after the marks are applied: what else goes that cannot be seen, all of it unless
    /// something is turned off, and whether the result is a file of its own. Back leaves the file as it is.</summary>
    internal sealed class RedactFinishPage : Page
    {
        private static readonly string[] Kinds = ["Comments", "Attachments", "Forms", "Layers", "Scripts", "Links", "Bookmarks"];
        private readonly bool[] _goes = [.. Kinds.Select(_ => true)];
        private readonly string _name;
        private readonly TextBlock _wrong;
        private bool _copy = true;

        /// <param name="app">The app it is shown in.</param>
        /// <param name="done">What was redacted. It stands on the page, because a message over the page would cover it.</param>
        internal RedactFinishPage(AppView app, string done) : base(app)
        {
            string stem = System.IO.Path.GetFileNameWithoutExtension(app.Reading!.File.Name);
            _name = (stem.EndsWith("_Redacted", StringComparison.OrdinalIgnoreCase) ? stem : stem + "_Redacted") + ".pdf";
            _wrong = Dialogs.Wrong(K);
            var body = new StackPanel();
            var said = K.Text(done, 15);
            said.FontWeight = FontWeight.SemiBold;
            said.Margin = new(0, 0, 0, 10);
            Avalonia.Automation.AutomationProperties.SetLiveSetting(said, Avalonia.Automation.AutomationLiveSetting.Polite);
            body.Children.Add(said);
            body.Children.Add(K.Text(W["RedactFinish_Message"], 15));
            for (int i = 0; i < Kinds.Length; i++)
            {
                int at = i;
                string name = W["RedactFinish_" + Kinds[i]];
                body.Children.Add(Line(name, null, K.Switch(true, name, on => _goes[at] = on)));
            }
            var note = K.Text(W["RedactFinish_Note"], 13, "DimTextBrush");
            note.Margin = new(0, 10, 0, 6);
            body.Children.Add(note);
            string copy = W.Of("RedactFinish_SaveCopy", _name);
            body.Children.Add(Line(copy, null, K.Switch(true, copy, on => _copy = on)));
            body.Children.Add(_wrong);
            // In words, as the desktop has them: an icon alone would not say which one leaves the rest in the file.
            var go = K.Primary("tick", W["RedactFinish_Continue"], () => Working = Clean(), words: true);
            go.Margin = new(0, 16, 0, 0);
            var skip = K.Act("x", W["RedactFinish_Skip"], Leave, "MutedTextBrush", words: true);
            skip.Margin = new(0, 6, 0, 0);
            skip.HorizontalAlignment = HorizontalAlignment.Center;
            body.Children.Add(go);
            body.Children.Add(skip);
            Child = Titled(W["RedactFinish_Title"], body);
        }

        /// <summary>Done when the cleanup asked for is in the file and the copy is written.</summary>
        internal Task Working { get; private set; } = Task.CompletedTask;

        // The words may still sit in a bookmark or a form field, so the file is checked when this is skipped too.
        internal override void Leave()
        {
            if (!Working.IsCompleted) return;
            App.Close(this);
            Working = Check();
        }

        private async Task Clean()
        {
            if (!Working.IsCompleted || App.Viewer is not { } viewer || App.Reading is not { } reading) return;
            _wrong.IsVisible = false;
            var file = reading.File;
            var choices = new PdfEngineIntegration.SanitizeChoices(_goes[0], _goes[1], _goes[2], _goes[3], _goes[4], _goes[5], _goes[6]);
            byte[] bytes;
            try { bytes = await Task.Run(() => Redacting.Clean(file, choices)); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                App.Host.Log(ex);
                _wrong.Say(W.Of("RedactFinish_Failed", ex.Message));
                return;
            }
            await viewer.Change(now => ReferenceEquals(now, file) ? bytes : null);
            App.Close(this);
            if (ReferenceEquals(reading.File, file) || !ReferenceEquals(App.Reading, reading)) return;
            App.Toast(W["RedactFinish_Done"]);
            await Check();
            if (_copy && ReferenceEquals(App.Reading, reading)) await App.SaveAs(_name);
        }

        private async Task Check()
        {
            if (App.Reading is not { } reading || reading.RedactWords.Count == 0) return;
            var file = reading.File;
            string[] words = [.. reading.RedactWords];
            if (Redacting.Marks(file).Count == 0) reading.RedactWords.Clear();
            string left = await Task.Run(() => Redacting.Surviving(file, words));
            if (left.Length > 0) await Dialogs.Tell(App, W["Lbl_Redact"], W.Of("Redact_TextSurvives", left));
        }
    }

    /// <summary>Find Text to Redact: words, a pattern or a kind of number, each match to keep or leave out, and
    /// a mark over every one kept.</summary>
    internal sealed class RedactFindPage : Page
    {
        private static readonly (PdfRedactionSearchKind Kind, string Key)[] Kinds =
        [
            (PdfRedactionSearchKind.ExactText, "RedactFind_KindText"), (PdfRedactionSearchKind.RegularExpression, "RedactFind_KindRegex"),
            (PdfRedactionSearchKind.EmailAddress, "RedactFind_KindEmail"), (PdfRedactionSearchKind.PhoneNumber, "RedactFind_KindPhone"),
            (PdfRedactionSearchKind.SocialSecurityNumber, "RedactFind_KindSsn"), (PdfRedactionSearchKind.PaymentCardNumber, "RedactFind_KindCard"),
            (PdfRedactionSearchKind.InternationalBankAccountNumber, "RedactFind_KindIban"),
        ];
        private readonly TextBox _query;
        private readonly Border _queryField;
        private readonly StackPanel _results = new();
        private readonly TextBlock _status = new() { FontSize = 15, TextWrapping = TextWrapping.Wrap, Margin = new(0, 12, 0, 0) };
        private readonly Control _mark;
        private PdfRedactionSearchKind _kind = PdfRedactionSearchKind.ExactText;
        private bool _matchCase;
        private List<PdfRedactionMatch> _found = [];
        private readonly HashSet<string> _left = [];
        private CancellationTokenSource? _searching;

        internal RedactFindPage(AppView app) : base(app)
        {
            _status.Foreground = K.P["TextBrush"];
            _query = K.Box("");
            (_query.AcceptsReturn, _query.TextWrapping, _query.MinHeight) = (true, TextWrapping.Wrap, 72);
            Avalonia.Automation.AutomationProperties.SetName(_query, W["RedactFind_Query"]);
            _queryField = K.Field(_query);
            _queryField.Margin = new(0, 6, 0, 0);
            // The one thing this screen does that is not its OK, in words as KillerNotes has them.
            var search = K.Primary("search", W["RedactFind_Search"], () => _ = Search(), words: true);
            search.Margin = new(0, 12, 0, 0);
            _mark = K.Act("tick", W["RedactFind_Mark"], Mark);
            _mark.IsVisible = false;
            var hint = K.Text(W["RedactFind_Hint"], 13, "DimTextBrush");
            hint.Margin = new(0, 6, 0, 0);
            var body = new StackPanel
            {
                Children =
                {
                    Pick(W.Short("RedactFind_Kind"), Kinds, () => Kinds.First(k => k.Kind == _kind), k => W[k.Key], k => { _kind = k.Kind; Typed(); }),
                    Label("RedactFind_Query"), _queryField,
                    Line(W["RedactFind_MatchCase"], null, K.Switch(false, W["RedactFind_MatchCase"], on => _matchCase = on)),
                    search, _status, _results, hint,
                },
            };
            Child = Titled(W["RedactFind_Title"], body, _mark);
            Typed();
        }

        /// <summary>Done when the last search has its results.</summary>
        internal Task Searching { get; private set; } = Task.CompletedTask;

        // A kind of number needs nothing typed.
        private void Typed() => _queryField.IsVisible = _kind is PdfRedactionSearchKind.ExactText or PdfRedactionSearchKind.RegularExpression;

        private Task Search() => Searching = Searched();

        private async Task Searched()
        {
            if (App.Reading is not { } reading) return;
            var file = reading.File;
            string[] queries = _queryField.IsVisible
                ? [.. (_query.Text ?? "").Replace("\r", "").Split('\n').Select(q => q.Trim()).Where(q => q.Length > 0).Distinct()]
                : [""];
            if (queries.Length == 0) return;
            _searching?.Cancel();
            var stop = _searching = new CancellationTokenSource();
            var kind = _kind;
            bool matchCase = _matchCase;
            try
            {
                var found = await Task.Run(() =>
                {
                    var reader = new PdfPageContentReader(file.Document);
                    var pages = new List<PdfPageContent?>(file.Pages.Count);
                    for (int i = 0; i < file.Pages.Count; i++)
                    {
                        stop.Token.ThrowIfCancellationRequested();
                        try { pages.Add(reader.Read(i)); }
                        catch (Exception ex) when (ex is not OutOfMemoryException and not OperationCanceledException) { pages.Add(null); }
                    }
                    var all = new List<PdfRedactionMatch>();
                    foreach (string query in queries)
                        all.AddRange(PdfRedactionSearch.Find(pages, new PdfRedactionSearchOptions { Kind = kind, Query = query, MatchCase = matchCase, Timeout = TimeSpan.FromSeconds(2) }, stop.Token).Matches);
                    return all;
                }, stop.Token);
                if (stop.IsCancellationRequested) return;
                _found = [.. found.OrderBy(m => m.PageIndex)];
                _left.Clear();
                Show();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or FormatException or System.Text.RegularExpressions.RegexMatchTimeoutException)
            {
                _found = [];
                Show();
                _status.Text = W.Of("RedactFind_Error", ex.Message);
            }
        }

        private void Show()
        {
            _results.Children.Clear();
            _mark.IsVisible = _found.Count > 0;
            if (_found.Count == 0) { _status.Text = W["RedactFind_None"]; return; }
            int pages = _found.Select(m => m.PageIndex).Distinct().Count();
            _status.Text = W.Counted("RedactFind_Results", pages, _found.Count, pages);
            var all = new StackPanel
            {
                Orientation = Avalonia.Layout.Orientation.Horizontal, Margin = new(0, 6, 0, 0),
                Children =
                {
                    K.IconButton("all", W["RedactFind_CheckAll"], () => { _left.Clear(); Show(); }),
                    K.IconButton("x", W["RedactFind_UncheckAll"], () => { _left.UnionWith(_found.Select(m => m.Id)); Show(); }, 16),
                },
            };
            _results.Children.Add(all);
            foreach (var page in _found.GroupBy(m => m.PageIndex))
            {
                _results.Children.Add(Heading(W.Of("RedactFind_Page", page.Key + 1)));
                foreach (var match in page)
                {
                    string id = match.Id;
                    _results.Children.Add(Line(match.Text, null, K.Switch(!_left.Contains(id), match.Text, on => { if (on) _left.Remove(id); else _left.Add(id); })));
                }
            }
        }

        private void Mark()
        {
            if (App.Viewer is not { } viewer) return;
            var kept = _found.Where(m => !_left.Contains(m.Id)).ToList();
            if (kept.Count == 0) return;
            App.Reading?.RedactWords.UnionWith(kept.Select(m => m.Text.Trim()).Where(text => text.Length > 0));
            App.Close(this);
            viewer.Change(file => Redacting.Mark(file, kept.SelectMany(m =>
            {
                var page = file.Info[m.PageIndex];
                var areas = m.Areas.Count > 0 ? m.Areas : [m.Bounds];
                return areas.Select(a => (m.PageIndex, new PdfContentBounds(a.Left + page.Left, a.Bottom + page.Bottom, a.Right + page.Left, a.Top + page.Bottom)));
            })));
            App.Toast(W.Of("Redact_MarkedSearch", kept.Count));
        }
    }

    /// <summary>Mark pages: whole pages marked, so everything on them is taken out.</summary>
    internal sealed class RedactPagesPage : Page
    {
        private readonly TextBox _pages;
        private readonly TextBlock _wrong;

        internal RedactPagesPage(AppView app) : base(app)
        {
            _pages = K.Box("1");
            Avalonia.Automation.AutomationProperties.SetName(_pages, W["Redact_MarkPages"]);
            _wrong = Dialogs.Wrong(K);
            var prompt = K.Text(W["Redact_MarkPagesPrompt"], 15);
            var field = K.Field(_pages);
            field.Margin = new(0, 10, 0, 0);
            Child = Titled(W["Redact_MarkPages"], new StackPanel { Children = { prompt, field, _wrong } }, K.Act("tick", W["Redact_MarkPagesConfirm"], Mark));
        }

        private void Mark()
        {
            if (App.Viewer is not { } viewer || App.Reading is not { } reading) return;
            string typed = _pages.Text ?? "";
            var pages = string.IsNullOrWhiteSpace(typed) ? [] : Burning.Range(typed, reading.File.Pages.Count);
            if (pages.Count == 0) { _wrong.Say(W["Print_NoPages"]); return; }
            App.Close(this);
            viewer.Change(file => Redacting.Mark(file, pages.Select(p => (p, Redacting.Whole(file.Info[p])))));
            App.Toast(W.Of("Redact_MarkedPages", pages.Count));
        }
    }
}
