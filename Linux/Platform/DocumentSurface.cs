// Controls/DocumentSurface.cs for Linux. The toolkit hands screen readers a value's text and where the focus is, but no caret, so the
// document's value is the page in view, and what the arrow keys arrive at is spoken as the name of the element that takes the focus.
using KillerPDF.Services;

namespace KillerPDF.Controls;

using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using AutomationControlType = Avalonia.Automation.Peers.AutomationControlType;
using AutomationPeer = Avalonia.Automation.Peers.AutomationPeer;
using AutomationProperties = Avalonia.Automation.AutomationProperties;
using Control = Avalonia.Controls.Control;

/// <summary>What the reading surface needs from the viewer that shows the document.</summary>
internal interface IDocumentReadingSource
{
    int PageCount { get; }
    int CurrentPage { get; }
    object Version { get; }
    PageReadingText PageText(int page);
    IReadOnlyList<Rect> ScreenRects(int page, int startCaret, int endCaret);
    (int Page, int Caret)? CaretFromScreenPoint(Point point);
    IReadOnlyList<(int Page, int Start, int End)> VisibleCaretRanges();
    void Select(int startPage, int startCaret, int endPage, int endCaret);
    (int StartPage, int StartCaret, int EndPage, int EndCaret)? Selection { get; }
    void ScrollToPage(int page);
    /// <summary>In Two Page view, the first page of the spread that Page Down (1) or Page Up (-1) turns to, or -1 with none left.
    /// Null in the other views, where those keys go one page.</summary>
    int? SpreadTurn(int direction) => null;
    void ScrollToCaret(int page, int caret, bool? alignToTop = null) => ScrollToPage(page);
    event Action? TextChanged;
    event Action? SelectionChanged;
}

/// <summary>The border around the document's pages. Tab reaches it, and the arrow keys, Home, End and the page keys then move through
/// the text by character, word, line and page, selecting with Shift.</summary>
internal sealed class DocumentSurface : Border
{
    private IDocumentReadingSource? _source;
    private DocumentTextModel? _model;
    private object? _modelVersion;
    private (TextPosition Start, TextPosition End, object Version)? _selected;
    private TextPosition? _anchor, _caret;
    private bool _selecting;
    // Two, because only a change of focus is spoken.
    private readonly Spoken[] _spoken = [new(), new()];

    public DocumentSurface()
    {
        Focusable = true;
        KillerFamily.Compat.Wpf.SetNoRing(this, true);   // no key puts a frame around the whole page
        foreach (var one in _spoken) { VisualChildren.Add(one); LogicalChildren.Add(one); }
        // Taking the focus is no reason to scroll the top of the document into view.
        AddHandler(RequestBringIntoViewEvent, (_, e) => { if (e.TargetObject == this || e.TargetObject is Spoken) e.Handled = true; });
    }

    internal IDocumentReadingSource? Source
    {
        get => _source;
        set
        {
            if (_source is not null) { _source.TextChanged -= Reset; _source.SelectionChanged -= OnSelection; }
            _source = value;
            if (_source is not null) { _source.TextChanged += Reset; _source.SelectionChanged += OnSelection; }
            Reset();
        }
    }

    /// <summary>The surface that has the keyboard, when an event came from it.</summary>
    internal static DocumentSurface? Reading(object? source) => source as DocumentSurface ?? (source as Spoken)?.Parent as DocumentSurface;

    private DocumentTextModel? Model
    {
        get
        {
            if (_source is not { } source) return null;
            object version = source.Version;
            if (_model is null || !Equals(version, _modelVersion))
            {
                Forget();
                _model = new DocumentTextModel(source.PageCount, page => source.PageText(page).Text);
                _modelVersion = version;
            }
            return _model;
        }
    }

    private void Forget() { _selected = null; _anchor = _caret = null; }
    private void Reset() { _model = null; Forget(); }
    private void OnSelection() { if (!_selecting) Forget(); }

    protected override Size MeasureOverride(Size available)
    {
        foreach (var one in _spoken) one.Measure(available);
        return base.MeasureOverride(available);
    }

    protected override Size ArrangeOverride(Size size)
    {
        foreach (var one in _spoken) one.Arrange(new Rect(0, 0, 1, 1));
        return base.ArrangeOverride(size);
    }

    /// <summary>A click leaves the keyboard with the panel that scrolls the pages.</summary>
    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        if (e.Source == this && e.NavigationMethod == NavigationMethod.Pointer) Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<ScrollViewer>(this)?.Focus();
    }

    internal static bool IsReadingNavigation(Key key, ModifierKeys modifiers) =>
        (modifiers & (ModifierKeys.Alt | ModifierKeys.Windows)) == 0
        && key is Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.PageUp or Key.PageDown
        && (!modifiers.HasFlag(ModifierKeys.Control) || key is not (Key.PageUp or Key.PageDown));

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || Reading(e.Source) != this || !IsReadingNavigation(e.Key, e.KeyModifiers)
            || Source is not { PageCount: > 0 } source || Model is not { } model) return;
        var (start, end) = Selection(source, model);
        TextPosition caret = _caret ?? end;
        bool extend = e.KeyModifiers.HasFlag(ModifierKeys.Shift), control = e.KeyModifiers.HasFlag(ModifierKeys.Control);
        TextPosition anchor = extend ? _anchor ?? start : caret, target = caret;
        ReadingUnit unit = e.Key is Key.PageUp or Key.PageDown ? ReadingUnit.Page : e.Key is Key.Up or Key.Down ? ReadingUnit.Line
            : e.Key is Key.Home or Key.End ? ReadingUnit.Character : control ? ReadingUnit.Word : ReadingUnit.Character;
        if (!extend && start != end && e.Key is Key.Left or Key.Right) target = e.Key == Key.Left ? start : end;
        // Both pages of a spread turn, as they do when the keyboard is anywhere else (#582).
        else if (!extend && e.Key is Key.PageUp or Key.PageDown && source.SpreadTurn(e.Key == Key.PageUp ? -1 : 1) is { } spread)
        {
            if (spread < 0) { e.Handled = true; return; }
            target = new TextPosition(spread, 0);
        }
        else if (e.Key == Key.Home) target = control ? model.Start : model.Enclosing(caret, ReadingUnit.Line).Start;
        else if (e.Key == Key.End)
        {
            target = control ? model.End : model.Enclosing(caret, ReadingUnit.Line).End;
            if (!control && target != model.End) target = model.Previous(target, ReadingUnit.Character);
        }
        else
        {
            if (unit is ReadingUnit.Line or ReadingUnit.Page) target = model.Enclosing(target, unit).Start;
            model.MoveEndpoint(ref target, unit, e.Key is Key.Left or Key.Up or Key.PageUp ? -1 : 1);
        }
        if (!extend) anchor = target;
        source.ScrollToCaret(target.Page, source.PageText(target.Page).CaretAt(target.Offset));
        Select(source, model, anchor <= target ? anchor : target, anchor <= target ? target : anchor);
        (_anchor, _caret) = (anchor, target);
        e.Handled = true;

        // A page is announced by the line it starts with, as is the start or the end of the document.
        if (unit == ReadingUnit.Page || control && e.Key is Key.Home or Key.End) unit = ReadingUnit.Line;
        var (from, to) = model.Enclosing(target, unit);
        var next = _spoken[0].IsFocused ? _spoken[1] : _spoken[0];
        AutomationProperties.SetName(next, model.GetText(from, to, 2000).Trim('\r', '\n'));
        next.Focus(NavigationMethod.Directional);
    }

    private (TextPosition Start, TextPosition End) Selection(IDocumentReadingSource source, DocumentTextModel model)
    {
        if (_selected is { } kept && Equals(kept.Version, source.Version)) return (model.Normalize(kept.Start), model.Normalize(kept.End));
        if (source.Selection is { } s)
        {
            PageReadingText first = source.PageText(s.StartPage), last = source.PageText(s.EndPage);
            var firstOffsets = first.SelectionOffsets(s.StartCaret, s.StartPage == s.EndPage ? s.EndCaret : first.CaretCount);
            var lastOffsets = s.StartPage == s.EndPage ? firstOffsets : last.SelectionOffsets(0, s.EndCaret);
            return (new(s.StartPage, firstOffsets.Start), new(s.EndPage, lastOffsets.End));
        }
        var caret = model.Normalize(new TextPosition(Math.Max(0, source.CurrentPage), 0));
        return (caret, caret);
    }

    // A selection on the pages is one span of carets, so a range in reading order selects from its first to its last character.
    private void Select(IDocumentReadingSource source, DocumentTextModel model, TextPosition from, TextPosition to)
    {
        (from, to) = (model.Normalize(from), model.Normalize(to));
        PageReadingText first = source.PageText(from.Page), last = source.PageText(to.Page);
        var firstRuns = first.Segments(from.Offset, from.Page == to.Page ? to.Offset : first.Text.Length);
        var lastRuns = from.Page == to.Page ? firstRuns : last.Segments(0, to.Offset);
        int startCaret = firstRuns.Count > 0 ? firstRuns.Min(r => r.Start) : first.CaretAt(from.Offset);
        int endCaret = lastRuns.Count > 0 ? lastRuns.Max(r => r.End) : last.CaretAt(to.Offset);
        _selected = (from, to, source.Version);
        _selecting = true;
        try { source.Select(from.Page, startCaret, to.Page, Math.Max(endCaret, from.Page == to.Page ? startCaret : 0)); }
        catch { _selected = null; throw; }
        finally { _selecting = false; }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new DocumentPeer(this);

    /// <summary>The document as a screen reader sees it: the text of the page in view, to read and not to write, and every line of the pages
    /// on screen as an element of its own, because a reader goes through a window by its elements' names and places.</summary>
    private sealed class DocumentPeer(DocumentSurface owner) : ControlAutomationPeer(owner), IValueProvider
    {
        private Dictionary<int, LinePeer[]>? _lines;   // by page, once a reader has asked
        private bool _looking;

        protected override IReadOnlyList<AutomationPeer> GetChildrenCore()
        {
            if (_lines is null)
            {
                _lines = Lines([]);
                owner.LayoutUpdated += (_, _) => LookAgain();   // scrolling, zooming and turning a page all end in one
            }
            return [.. base.GetChildrenCore() ?? [], .. _lines.Values.SelectMany(lines => lines)];
        }

        // A page whose lines are the ones already there keeps its elements, so a reader isn't told of new ones.
        private Dictionary<int, LinePeer[]> Lines(Dictionary<int, LinePeer[]> before)
        {
            var now = new Dictionary<int, LinePeer[]>();
            if (owner.Source is not { PageCount: > 0 } source) return now;
            foreach (int page in source.VisibleCaretRanges().Select(range => range.Page).Distinct())
            {
                var lines = source.PageText(page).Lines();
                now[page] = before.TryGetValue(page, out var kept) && kept.Select(peer => peer.Line).SequenceEqual(lines) ? kept
                    : [.. lines.Select(line => new LinePeer(owner, page, line))];
            }
            return now;
        }

        private void LookAgain()
        {
            if (_looking || _lines is null) return;
            _looking = true;
            DispatcherTimer.RunOnce(() =>
            {
                _looking = false;
                var now = Lines(_lines);
                if (now.Count == _lines.Count && now.All(page => _lines.GetValueOrDefault(page.Key) == page.Value)) return;
                _lines = now;
                InvalidateChildren();
            }, TimeSpan.FromMilliseconds(250));
        }

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Document;
        protected override string GetClassNameCore() => "PdfDocument";
        // Named after the open file, so a screen reader says which document it entered. One that has no file yet goes by the window.
        protected override string? GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name
            : Path.GetFileName(Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<PdfViewer>(owner)?.OriginalFileRef) is { Length: > 0 } file ? file
            : (TopLevel.GetTopLevel(owner) as Window)?.Title;
        protected override bool IsControlElementCore() => true;
        protected override bool IsContentElementCore() => true;
        public bool IsReadOnly => true;
        public string? Value => owner.Source is { PageCount: > 0 } source ? source.PageText(Math.Clamp(source.CurrentPage, 0, source.PageCount - 1)).Text : "";
        public void SetValue(string? value) => throw new InvalidOperationException();
    }

    /// <summary>One line of a page: its words, and the part of it that is on screen.</summary>
    private sealed class LinePeer(DocumentSurface owner, int page, (string Words, int Start, int End) line) : AutomationPeer
    {
        private AutomationPeer? _parent;

        internal (string Words, int Start, int End) Line => line;

        /// <summary>Where the line shows, in the window, or null when none of it does.</summary>
        private Rect? Place()
        {
            if (_parent is null || owner.Source is not { } source || TopLevel.GetTopLevel(owner) is not { } window) return null;
            Rect? place = null;
            foreach (var part in source.ScreenRects(page, line.Start, line.End))
            {
                var inside = new Rect(window.PointFromScreen(part.TopLeft), window.PointFromScreen(part.BottomRight));
                place = place?.Union(inside) ?? inside;
            }
            return place;
        }

        protected override string GetNameCore() => line.Words;
        protected override string GetClassNameCore() => "PdfLine";
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
        protected override Rect GetBoundingRectangleCore() => Place() ?? default;
        protected override bool IsOffscreenCore() => Place() is null;
        protected override void BringIntoViewCore() => owner.Source?.ScrollToCaret(page, line.Start);
        protected override AutomationPeer? GetParentCore() => _parent;
        protected override bool TrySetParent(AutomationPeer? parent) { _parent = parent; return true; }
        protected override IReadOnlyList<AutomationPeer> GetOrCreateChildrenCore() => [];
        protected override bool IsControlElementCore() => true;
        protected override bool IsContentElementCore() => true;
        protected override bool IsEnabledCore() => true;
        protected override bool IsKeyboardFocusableCore() => false;
        protected override bool HasKeyboardFocusCore() => false;
        protected override void SetFocusCore() { }
        protected override bool ShowContextMenuCore() => false;
        protected override AutomationPeer? GetLabeledByCore() => null;
        protected override string? GetAutomationIdCore() => null;
        protected override string? GetAcceleratorKeyCore() => null;
        protected override string? GetAccessKeyCore() => null;
    }

    /// <summary>Holds the focus for what was just read. There is nothing to see.</summary>
    private sealed class Spoken : Control
    {
        public Spoken() { Focusable = true; IsTabStop = false; IsHitTestVisible = false; FocusAdorner = null; }
        protected override AutomationPeer OnCreateAutomationPeer() => new SpokenPeer(this);
        private sealed class SpokenPeer(Spoken owner) : ControlAutomationPeer(owner)
        {
            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
            protected override bool IsControlElementCore() => true;
            protected override bool IsContentElementCore() => true;
        }
    }
}
