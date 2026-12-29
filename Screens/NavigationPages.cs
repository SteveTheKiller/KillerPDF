using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Authoring;
using KillerPDF.Services;

namespace KillerPDF.Screens
{
    /// <summary>A document report, as the desktop's report windows show it: the same text in the app's language,
    /// which can be selected and copied.</summary>
    internal sealed class ReportPage : Page
    {
        internal ReportPage(AppView app, string title, string text, Control? below = null) : base(app)
        {
            Text = text;
            var body = new StackPanel();
            var words = new SelectableTextBlock
            {
                Text = text, FontSize = 14, TextWrapping = TextWrapping.Wrap,
                Foreground = K.P["TextBrush"] as IBrush, Margin = new(0, 8, 0, 0),
            };
            AutomationProperties.SetName(words, title);
            body.Children.Add(words);
            if (below != null) body.Children.Add(below);
            Child = Titled(title, body);
        }

        internal string Text { get; }

        /// <summary>The words the reports use, from the desktop's strings.</summary>
        internal static Func<string, string> Words(Words w) => key => w[key.StartsWith("Str_", StringComparison.Ordinal) ? key[4..] : key];

        /// <summary>Builds a report from the open file, or says what went wrong.</summary>
        internal static void Show(AppView app, string title, Func<PdfDocument, Func<string, string>, string> report)
        {
            string text;
            try { text = report(app.Reading!.File.Document, Words(app.Kit.W)); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                app.Host.Log(ex);
                app.Toast(app.Kit.W["DocumentTools_Failed"] + " " + ex.Message);
                return;
            }
            app.Show(new ReportPage(app, title, text));
        }
    }

    /// <summary>The desktop's Navigation audit: what is wrong with the links and bookmarks, and, when there are
    /// unsafe or broken links, switches to take them out.</summary>
    internal sealed class NavigationAuditPage : Page
    {
        private bool _unsafe, _unresolved;

        internal NavigationAuditPage(AppView app) : base(app)
        {
            var file = app.Reading!.File;
            IReadOnlyList<PdfNavigationFinding> findings = [];
            try { findings = PdfNavigationAudit.Inspect(file.Document); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { app.Host.Log(ex); }
            Findings = findings;
            var body = new StackPanel();
            string text = findings.Count == 0 ? W["Navigation_None"] : LocalizedReports.NavigationAudit(findings, ReportPage.Words(W));
            body.Children.Add(new SelectableTextBlock { Text = text, FontSize = 14, TextWrapping = TextWrapping.Wrap, Foreground = K.P["TextBrush"] as IBrush, Margin = new(0, 8, 0, 0) });
            bool hasUnsafe = findings.Any(f => f.Code == PdfNavigationFindingCode.LinkUnsafeUri);
            bool hasUnresolved = findings.Any(f => f.Code == PdfNavigationFindingCode.LinkUnresolvedDestination);
            bool editable = Marks.CanEdit(file.Document) && (hasUnsafe || hasUnresolved);
            if (editable)
            {
                if (hasUnsafe) body.Children.Add(Line(W["Navigation_RemoveUnsafe"], null, K.Switch(false, W["Navigation_RemoveUnsafe"], on => _unsafe = on)));
                if (hasUnresolved) body.Children.Add(Line(W["Navigation_RemoveUnresolved"], null, K.Switch(false, W["Navigation_RemoveUnresolved"], on => _unresolved = on)));
            }
            Child = Titled(W["DocumentTools_NavigationAudit"], body, editable ? K.Act("tick", W["Navigation_Repair"], () => _ = Repair(_unsafe, _unresolved)) : null);
        }

        internal IReadOnlyList<PdfNavigationFinding> Findings { get; }

        internal Task Changing { get; private set; } = Task.CompletedTask;

        internal Task Repair(bool removeUnsafe, bool removeUnresolved)
        {
            if (!removeUnsafe && !removeUnresolved || App.Viewer is not { } viewer) return Task.CompletedTask;
            App.Close(this);
            return Changing = Run();
            async Task Run()
            {
                await viewer.Change(file =>
                {
                    ReadOnlyMemory<byte> bytes = file.Bytes;
                    if (removeUnsafe) bytes = PdfNavigationMacro.Execute(PdfNavigationMacro.RemoveUnsafeLinksStep(), bytes);
                    if (removeUnresolved) bytes = PdfNavigationMacro.Execute(PdfNavigationMacro.RemoveUnresolvedLinksStep(), bytes);
                    return bytes.ToArray();
                });
                App.Toast(W["Navigation_Updated"]);
            }
        }
    }

    /// <summary>The desktop's Generate bookmarks: what counts as a heading, then the headings found, each kept or
    /// left out, added to the outline as one change.</summary>
    internal sealed class AutoBookmarksPage : Page
    {
        private readonly TextBox _size = new(), _length = new(), _depth = new(), _pattern = new();
        private bool _tags = true, _styled = true, _running = true;
        private readonly TextBlock _wrong;

        internal AutoBookmarksPage(AppView app) : base(app)
        {
            _wrong = Wrong();
            var body = new StackPanel();
            TextBox Number(string key, string value)
            {
                var box = K.Box("");
                box.Text = value;
                AutomationProperties.SetName(box, W[key]);
                body.Children.Add(Label(key));
                var field = K.Field(box);
                field.Margin = new(0, 4, 0, 0);
                body.Children.Add(field);
                return box;
            }
            _size = Number("AutoBookmarks_MinimumSize", "14");
            _length = Number("AutoBookmarks_MaximumLength", "160");
            _depth = Number("AutoBookmarks_MaximumDepth", "6");
            _pattern = Number("AutoBookmarks_TitlePattern", "");
            body.Children.Add(Line(W["AutoBookmarks_UseTags"], null, K.Switch(true, W["AutoBookmarks_UseTags"], on => _tags = on)));
            body.Children.Add(Line(W["AutoBookmarks_StyledHeadings"], null, K.Switch(true, W["AutoBookmarks_StyledHeadings"], on => _styled = on)));
            body.Children.Add(Line(W["AutoBookmarks_SkipRunning"], null, K.Switch(true, W["AutoBookmarks_SkipRunning"], on => _running = on)));
            body.Children.Add(_wrong);
            Child = Titled(W["DocumentTools_AutoBookmarks"], body, K.Act("search", W["AutoBookmarks_Detect"], Detect));
        }

        internal PdfBookmarkDetectionOptions? Options()
        {
            var culture = CultureInfo.CurrentCulture;
            if (!double.TryParse(_size.Text, NumberStyles.Float, culture, out double size) || !double.IsFinite(size) || size <= 0
                || !int.TryParse(_length.Text, NumberStyles.Integer, culture, out int length) || length < 1
                || !int.TryParse(_depth.Text, NumberStyles.Integer, culture, out int depth) || depth is < 1 or > 256)
            {
                _wrong.Say(W["AutoBookmarks_Invalid"]);
                return null;
            }
            string pattern = (_pattern.Text ?? "").Trim();
            try { _ = new System.Text.RegularExpressions.Regex(pattern, System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)); }
            catch (ArgumentException)
            {
                _wrong.Say(W["AutoBookmarks_InvalidPattern"]);
                return null;
            }
            return new PdfBookmarkDetectionOptions
            {
                MinimumPointSize = size, MaximumTitleLength = length, MaximumDepth = depth,
                TitlePattern = pattern.Length == 0 ? null : pattern,
                UseDocumentTags = _tags, DetectStyledHeadings = _styled, ExcludeRunningText = _running,
            };
        }

        private void Detect()
        {
            if (Options() is not { } options) return;
            var document = App.Reading!.File.Document;
            IReadOnlyList<PdfBookmarkProposal> found;
            try { found = PdfBookmarkGeneration.DetectHeadings(document, options); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                App.Host.Log(ex);
                _wrong.Say(W["AutoBookmarks_Failed"] + " " + ex.Message);
                return;
            }
            if (found.Count == 0)
            {
                _wrong.Say(W[HasText(document) ? "AutoBookmarks_NoneFound" : "AutoBookmarks_NoText"]);
                return;
            }
            App.Close(this);
            App.Show(new BookmarkReviewPage(App, found));
        }

        private static bool HasText(PdfDocument document)
        {
            var reader = new PdfPageContentReader(document);
            for (int page = 0; page < reader.PageCount; page++)
                if (reader.Read(page).Letters.Count > 0) return true;
            return false;
        }
    }

    /// <summary>The headings Generate bookmarks found, each with a switch to keep it and its page and level. A tap
    /// on the words changes them.</summary>
    internal sealed class BookmarkReviewPage : Page
    {
        private readonly List<PdfBookmarkProposal> _proposals;
        private readonly bool[] _kept;
        private readonly StackPanel _list = new();

        internal BookmarkReviewPage(AppView app, IReadOnlyList<PdfBookmarkProposal> proposals) : base(app)
        {
            _proposals = [.. proposals];
            _kept = [.. proposals.Select(p => p.Decision != PdfBookmarkProposalDecision.Rejected)];
            var help = K.Text(W["AutoBookmarks_ReviewHelp"], 14, "MutedTextBrush");
            help.Margin = new(0, 4, 0, 8);
            Fill();
            Child = Titled(W["AutoBookmarks_Review"], new StackPanel { Children = { help, _list } }, K.Act("tick", W["AutoBookmarks_AddSelected"], () => _ = Add()));
        }

        internal Task Changing { get; private set; } = Task.CompletedTask;

        private void Fill()
        {
            _list.Children.Clear();
            for (int i = 0; i < _proposals.Count; i++)
            {
                int at = i;
                var p = _proposals[i];
                string hint = W["AutoBookmarks_Page"] + " " + (p.PageIndex + 1).ToString(CultureInfo.CurrentCulture)
                    + " · " + W["AutoBookmarks_Level"] + " " + p.Level.ToString(CultureInfo.CurrentCulture);
                var line = Line(p.Title, hint, K.Switch(_kept[at], p.Title, on => _kept[at] = on), () => _ = Rename(at));
                line.Margin = new((p.Level - 1) * 14, 0, 0, 0);
                _list.Children.Add(line);
            }
        }

        private async Task Rename(int at)
        {
            string? title = await Dialogs.Line(App, W["AutoBookmarks_Title"], _proposals[at].Title, W["Btn_OK"], text => text.Length == 0 ? W["AutoBookmarks_InvalidTitle"] : null);
            if (title == null) return;
            _proposals[at] = _proposals[at] with { Title = title };
            Fill();
        }

        internal void Keep(int at, bool keep) => _kept[at] = keep;

        internal Task Add()
        {
            if (!_kept.Any(k => k))
            {
                App.Toast(W["AutoBookmarks_NoneSelected"]);
                return Task.CompletedTask;
            }
            if (App.Viewer is not { } viewer) return Task.CompletedTask;
            PdfBookmarkProposal[] decided = [.. _proposals.Select((p, i) => p with { Decision = _kept[i] ? PdfBookmarkProposalDecision.Accepted : PdfBookmarkProposalDecision.Rejected })];
            App.Close(this);
            return Changing = Run();
            async Task Run()
            {
                await viewer.Change(file => PdfBookmarkGeneration.Apply(file.Document, decided));
                App.Toast(string.Format(CultureInfo.CurrentCulture, W["AutoBookmarks_Added"], _kept.Count(k => k)));
            }
        }
    }

    /// <summary>The desktop's Page labels: ranges, each starting on a page, with a numbering style, a prefix and a
    /// first number. Saved as one change.</summary>
    internal sealed class PageLabelsPage : Page
    {
        private readonly List<Range> _ranges = [new()];
        private readonly StackPanel _list = new();
        private readonly TextBlock _wrong;
        private readonly int _pages;

        private sealed class Range
        {
            internal string Page = "1", Prefix = "", Start = "1";
            internal PdfPageLabelStyle Style = PdfPageLabelStyle.Decimal;
        }

        private Action<IReadOnlyList<PdfPageLabelMacroRange>>? _done;

        /// <summary>The ranges of a macro's page labels step, for any number of pages as on the desktop, handed back
        /// to <paramref name="done"/> instead of applied.</summary>
        internal static PageLabelsPage ForStep(AppView app, IReadOnlyList<PdfPageLabelMacroRange>? ranges, Action<IReadOnlyList<PdfPageLabelMacroRange>> done)
        {
            var page = new PageLabelsPage(app, int.MaxValue) { _done = done };
            var culture = CultureInfo.CurrentCulture;
            foreach (var (range, at) in (ranges ?? []).Select((r, i) => (r, i)))
                page.Set(at, (range.PageIndex + 1).ToString(culture), range.Style, range.Prefix ?? "", range.StartNumber.ToString(culture));
            return page;
        }

        internal PageLabelsPage(AppView app) : this(app, app.Reading!.File.Pages.Count) { }

        private PageLabelsPage(AppView app, int pages) : base(app)
        {
            _pages = pages;
            _wrong = Wrong();
            var help = K.Text(W["PageLabels_Help"], 14, "MutedTextBrush");
            help.Margin = new(0, 4, 0, 4);
            var add = K.Act("plus", W["PageLabels_AddRange"], () => { _ranges.Add(new Range { Page = "" }); Fill(); }, "PrimaryBrush", words: true);
            add.Margin = new(0, 12, 0, 0);
            Fill();
            Child = Titled(W["DocumentTools_PageLabels"], new StackPanel { Children = { help, _list, add, _wrong } }, K.Act("tick", W["DocInfo_Save"], () => _ = Save()));
        }

        internal Task Changing { get; private set; } = Task.CompletedTask;

        private (string Name, PdfPageLabelStyle Style)[] LabelStyles =>
        [
            (W["PageLabels_Decimal"], PdfPageLabelStyle.Decimal), (W["PageLabels_UpperRoman"], PdfPageLabelStyle.UpperRoman),
            (W["PageLabels_LowerRoman"], PdfPageLabelStyle.LowerRoman), (W["PageLabels_UpperLetters"], PdfPageLabelStyle.UpperLetters),
            (W["PageLabels_LowerLetters"], PdfPageLabelStyle.LowerLetters), (W["PageLabels_PrefixOnly"], PdfPageLabelStyle.None),
        ];

        private void Fill()
        {
            _list.Children.Clear();
            foreach (var range in _ranges)
            {
                var card = new StackPanel();
                TextBox Box(string key, string value, Action<string> set)
                {
                    var box = K.Box("");
                    box.Text = value;
                    AutomationProperties.SetName(box, W[key]);
                    box.TextChanged += (_, _) => set(box.Text ?? "");
                    card.Children.Add(Label(key));
                    var field = K.Field(box);
                    field.Margin = new(0, 4, 0, 0);
                    card.Children.Add(field);
                    return box;
                }
                Box("PageLabels_FirstPage", range.Page, v => range.Page = v);
                card.Children.Add(Label("PageLabels_Style"));
                var style = Choose(W["PageLabels_Style"], LabelStyles.First(s => s.Style == range.Style).Name, () =>
                    Dialogs.List(App, W["PageLabels_Style"], LabelStyles.Select(s => (s.Name, (string?)null, s.Style == range.Style, (Action)(() => { range.Style = s.Style; Fill(); })))));
                style.Margin = new(0, 4, 0, 0);
                card.Children.Add(style);
                Box("PageLabels_Prefix", range.Prefix, v => range.Prefix = v);
                Box("PageLabels_Start", range.Start, v => range.Start = v);
                if (_ranges.Count > 1)
                {
                    var remove = K.Act("trash", W["Portfolio_Remove"], () => { _ranges.Remove(range); Fill(); }, "MutedTextBrush", words: true);
                    remove.Margin = new(0, 8, 0, 0);
                    card.Children.Add(remove);
                }
                _list.Children.Add(new Border { Child = card, Padding = new(0, 4, 0, 14), BorderBrush = K.P.Flat("MenuBorderBrush"), BorderThickness = new(0, 0, 0, 1) });
            }
        }

        internal IReadOnlyList<PdfPageLabelMacroRange>? Ranges()
        {
            var culture = CultureInfo.CurrentCulture;
            var ranges = new List<PdfPageLabelMacroRange>();
            foreach (var range in _ranges)
            {
                string? prefix = range.Prefix.Trim() is { Length: > 0 } p ? p : null;
                if (!int.TryParse(range.Page, NumberStyles.Integer, culture, out int page) || page < 1 || page > _pages
                    || !int.TryParse(range.Start, NumberStyles.Integer, culture, out int start) || start < 1
                    || range.Style == PdfPageLabelStyle.None && prefix == null)
                    return null;
                ranges.Add(new PdfPageLabelMacroRange(page - 1, range.Style, prefix, start));
            }
            if (ranges.Count == 0 || ranges.Select(r => r.PageIndex).Distinct().Count() != ranges.Count) return null;
            return [.. ranges.OrderBy(r => r.PageIndex)];
        }

        internal void Set(int at, string page, PdfPageLabelStyle style, string prefix, string start)
        {
            while (_ranges.Count <= at) _ranges.Add(new Range());
            (_ranges[at].Page, _ranges[at].Style, _ranges[at].Prefix, _ranges[at].Start) = (page, style, prefix, start);
            Fill();
        }

        internal Task Save()
        {
            if (Ranges() is not { } ranges)
            {
                _wrong.Say(string.Format(CultureInfo.CurrentCulture, W["PageLabels_Invalid"], _pages));
                return Task.CompletedTask;
            }
            if (_done != null) { App.Close(this); _done(ranges); return Task.CompletedTask; }
            if (App.Viewer is not { } viewer) return Task.CompletedTask;
            App.Close(this);
            return Changing = Run();
            async Task Run()
            {
                await viewer.Change(file => PdfNavigationMacro.Execute(PdfNavigationMacro.PageLabelsStep(ranges), file.Bytes).ToArray());
                App.Toast(W["PageLabels_Updated"]);
            }
        }
    }

    /// <summary>The desktop's Initial view: how the PDF asks a viewer to open it, its layout, side panel, page and
    /// zoom, and what the viewer's window does.</summary>
    internal sealed class InitialViewPage : Page
    {
        internal enum Zoom { Preserve, FitPage, FitWidth, FitHeight, ActualSize, Custom }

        private readonly PdfInitialView _current;
        private readonly int _pages;
        private readonly TextBox _page, _percent;
        private readonly TextBlock _wrong;
        private PdfViewerPreferences _preferences;

        internal InitialViewPage(AppView app) : base(app)
        {
            var info = PdfDocumentInformation.Read(app.Reading!.File.Document);
            (_current, _pages, _preferences) = (info.InitialView, info.PageCount, info.InitialView.ViewerPreferences);
            Layout = _current.PageLayout;
            Mode = _current.PageMode;
            Zooming = CurrentZoom(_current);
            _wrong = Wrong();
            var body = new StackPanel();
            body.Children.Add(Pick(W["InitialView_Layout"], Layouts, () => Layout, v => Called(Layouts(), v), v => Layout = v));
            body.Children.Add(Pick(W["InitialView_Panel"], Modes, () => Mode, v => Called(Modes(), v), v => Mode = v));
            _page = K.Box("");
            _page.Text = _current.PageIndex is int page ? (page + 1).ToString(CultureInfo.CurrentCulture) : "";
            AutomationProperties.SetName(_page, W["InitialView_OpenPage"]);
            body.Children.Add(Label("InitialView_OpenPage"));
            body.Children.Add(K.Field(_page));
            body.Children.Add(Pick(W["InitialView_Zoom"], Zooms, () => Zooming, v => Called(Zooms(), v), v => { Zooming = v; _percent!.IsEnabled = v == Zoom.Custom; }));
            _percent = K.Box("");
            _percent.Text = (Percent(_current) ?? 100).ToString("0.##", CultureInfo.CurrentCulture);
            _percent.IsEnabled = Zooming == Zoom.Custom;
            AutomationProperties.SetName(_percent, W["InitialView_ZoomPercent"]);
            body.Children.Add(Label("InitialView_ZoomPercent"));
            body.Children.Add(K.Field(_percent));
            void Check(string key, bool now, Func<PdfViewerPreferences, bool, PdfViewerPreferences> set) =>
                body.Children.Add(Line(W[key], null, K.Switch(now, W[key], on => _preferences = set(_preferences, on))));
            Check("InitialView_HideToolbar", _preferences.HideToolbar, (p, on) => p with { HideToolbar = on });
            Check("InitialView_HideMenu", _preferences.HideMenuBar, (p, on) => p with { HideMenuBar = on });
            Check("InitialView_HideWindowUi", _preferences.HideWindowUi, (p, on) => p with { HideWindowUi = on });
            Check("InitialView_DisplayTitle", _preferences.DisplayDocumentTitle, (p, on) => p with { DisplayDocumentTitle = on });
            Check("InitialView_FitWindow", _preferences.FitWindow, (p, on) => p with { FitWindow = on });
            Check("InitialView_CenterWindow", _preferences.CenterWindow, (p, on) => p with { CenterWindow = on });
            Check("InitialView_PickTray", _preferences.PickTrayByPdfSize, (p, on) => p with { PickTrayByPdfSize = on });
            body.Children.Add(_wrong);
            Child = Titled(W["DocumentTools_InitialView"], body, Marks.CanEdit(app.Reading.File.Document) ? K.Act("tick", W["DocInfo_Save"], () => _ = Save()) : null);
        }

        internal PdfPageLayout? Layout { get; set; }
        internal PdfPageMode? Mode { get; set; }
        internal Zoom Zooming { get; set; }
        internal Task Changing { get; private set; } = Task.CompletedTask;

        private static string Called<T>(IEnumerable<(string Name, T Value)> choices, T value) => choices.First(c => EqualityComparer<T>.Default.Equals(c.Value, value)).Name;

        private IEnumerable<(string, PdfPageLayout?)> Layouts() =>
        [
            (W["InitialView_Default"], null), (W["View_Single"], PdfPageLayout.SinglePage), (W["View_Continuous"], PdfPageLayout.OneColumn),
            (W["InitialView_TwoColumnsLeft"], PdfPageLayout.TwoColumnLeft), (W["InitialView_TwoColumnsRight"], PdfPageLayout.TwoColumnRight),
            (W["InitialView_TwoPagesLeft"], PdfPageLayout.TwoPageLeft), (W["InitialView_TwoPagesRight"], PdfPageLayout.TwoPageRight),
        ];

        private IEnumerable<(string, PdfPageMode?)> Modes() =>
        [
            (W["InitialView_Default"], null), (W["InitialView_NoPanel"], PdfPageMode.UseNone), (W["InitialView_Outlines"], PdfPageMode.UseOutlines),
            (W["InitialView_Thumbnails"], PdfPageMode.UseThumbs), (W["KS_FullScreen"], PdfPageMode.FullScreen),
            (W["InitialView_Layers"], PdfPageMode.UseOptionalContent), (W["InitialView_Attachments"], PdfPageMode.UseAttachments),
        ];

        private IEnumerable<(string, Zoom)> Zooms() =>
        [
            (W["InitialView_Default"], Zoom.Preserve), (W["Zoom_FitPage"], Zoom.FitPage), (W["Zoom_FitWidth"], Zoom.FitWidth),
            (W["InitialView_FitHeight"], Zoom.FitHeight), (W["InitialView_ActualSize"], Zoom.ActualSize), (W["InitialView_CustomZoom"], Zoom.Custom),
        ];

        private Border Pick<T>(string title, Func<IEnumerable<(string, T)>> choices, Func<T> now, Func<T, string> name, Action<T> choose) =>
            Pick(title, choices().Select(c => c.Item2), now, name, choose);

        // As the desktop's dialog reads them.
        private static Zoom CurrentZoom(PdfInitialView view) => view.Destination?.Kind switch
        {
            PdfDestinationKind.Fit => Zoom.FitPage,
            PdfDestinationKind.FitH => Zoom.FitWidth,
            PdfDestinationKind.FitV => Zoom.FitHeight,
            PdfDestinationKind.Xyz when Percent(view) == 100 => Zoom.ActualSize,
            PdfDestinationKind.Xyz when Percent(view).HasValue => Zoom.Custom,
            _ => Zoom.Preserve,
        };

        private static double? Percent(PdfInitialView view) =>
            view.Destination?.Kind == PdfDestinationKind.Xyz && view.Destination.Values.Count >= 3 && view.Destination.Values[2] is double zoom ? zoom * 100 : null;

        internal PdfInitialView? Chosen()
        {
            string pageText = (_page.Text ?? "").Trim();
            int? pageIndex;
            PdfDestination? destination;
            string? named = null;
            if (pageText.Length == 0 && Zooming == Zoom.Preserve)
                (pageIndex, destination, named) = (_current.PageIndex, _current.Destination, _current.NamedDestination);
            else
            {
                int page = 1;
                if (pageText.Length != 0 && (!int.TryParse(pageText, NumberStyles.Integer, CultureInfo.CurrentCulture, out page) || page < 1 || page > _pages)) return null;
                pageIndex = page - 1;
                destination = Zooming switch
                {
                    Zoom.Preserve => _current.Destination ?? PdfDestination.FitPage(),
                    Zoom.FitPage => PdfDestination.FitPage(),
                    Zoom.FitWidth => PdfDestination.FitWidth(),
                    Zoom.FitHeight => PdfDestination.FitHeight(),
                    Zoom.ActualSize => PdfDestination.At(zoom: 1),
                    _ => double.TryParse((_percent.Text ?? "").Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out double percent) && percent is >= 1 and <= 6400
                        ? PdfDestination.At(zoom: percent / 100.0) : null,
                };
                if (destination == null) return null;
            }
            return new PdfInitialView { PageLayout = Layout, PageMode = Mode, PageIndex = pageIndex, Destination = destination, NamedDestination = named, ViewerPreferences = _preferences };
        }

        internal Task Save()
        {
            if (Chosen() is not { } view)
            {
                _wrong.Say(W["InitialView_Invalid"]);
                return Task.CompletedTask;
            }
            if (App.Viewer is not { } viewer) return Task.CompletedTask;
            App.Close(this);
            return Changing = Run();
            async Task Run()
            {
                await viewer.Change(file => view.Apply(file.Document));
                App.Toast(W["InitialView_Updated"]);
            }
        }
    }

    /// <summary>The desktop's Insert table of contents: pages at the front that list the bookmarks and link to
    /// them, with a title and how deep the list goes.</summary>
    internal sealed class ContentsPage : Page
    {
        private readonly TextBox _title, _depth;
        private readonly TextBlock _wrong;

        internal ContentsPage(AppView app, int entries) : base(app)
        {
            _wrong = Wrong();
            var body = new StackPanel();
            var count = K.Text(string.Format(CultureInfo.CurrentCulture, W["DocumentTools_TocEntries"], entries), 14, "MutedTextBrush");
            count.Margin = new(0, 4, 0, 0);
            body.Children.Add(count);
            _title = K.Box("");
            _title.Text = W["DocumentTools_TocDefaultTitle"];
            AutomationProperties.SetName(_title, W["DocumentTools_TocTitle"]);
            body.Children.Add(Label("DocumentTools_TocTitle"));
            body.Children.Add(K.Field(_title));
            _depth = K.Box("");
            _depth.Text = "6";
            AutomationProperties.SetName(_depth, W["DocumentTools_TocDepth"]);
            body.Children.Add(Label("DocumentTools_TocDepth"));
            body.Children.Add(K.Field(_depth));
            body.Children.Add(_wrong);
            Child = Titled(W["DocumentTools_InsertToc"], body, K.Act("tick", W["DocumentTools_InsertToc"], () => _ = Insert()));
        }

        internal Task Changing { get; private set; } = Task.CompletedTask;

        /// <summary>Opens the page, or says the document needs bookmarks first.</summary>
        internal static void Show(AppView app)
        {
            int entries = 0;
            try { entries = PdfTableOfContentsPlanner.Plan(app.Reading!.File.Document, 6).Entries.Count; }
            catch (Exception ex) when (ex is not OutOfMemoryException) { app.Host.Log(ex); }
            if (entries == 0) { app.Toast(app.Kit.W["DocumentTools_TocNeedsBookmarks"]); return; }
            app.Show(new ContentsPage(app, entries));
        }

        internal Task Insert()
        {
            string title = (_title.Text ?? "").Trim();
            if (title.Length == 0 || !int.TryParse(_depth.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out int depth) || depth is < 1 or > 6)
            {
                _wrong.Say(W["DocumentTools_TocInvalid"]);
                return Task.CompletedTask;
            }
            if (App.Viewer is not { } viewer) return Task.CompletedTask;
            App.Close(this);
            return Changing = Run();
            async Task Run()
            {
                int inserted = 0;
                IReadOnlyList<System.Text.Rune> missing = [];
                await viewer.Change(file =>
                {
                    var result = PdfTableOfContentsWriter.Write(file.Document, new PdfTableOfContentsWriteOptions
                        { Title = title, MaximumDepth = depth, Letters = Services.ContentsLetters.Layout() });
                    (inserted, missing) = (result.InsertedPageCount, result.MissingCharacters);
                    return result.Document;
                });
                // One message at a time, and the pages can be seen.
                if (inserted > 0 && missing.Count > 0) App.Toast(Services.LocalizedReports.MissingCharacters(missing, ReportPage.Words(W)));
                else if (inserted > 0) App.Toast(W.Of(inserted == 1 ? "DocumentTools_TocInserted_One" : "DocumentTools_TocInserted", inserted));
                viewer.GoTo(0);
            }
        }
    }
}
