using Avalonia;
using Avalonia.Animation;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Writing;

namespace KillerPDF.Screens
{
    internal enum PanelMode { Pages, Recent, Outline, Tools }

    /// <summary>How the pages are laid out: one under the other, one at a time, two side by side, or small
    /// in a grid.</summary>
    internal enum PageView { Continuous, Single, SideBySide, Grid }

    /// <summary>What is kept of an open document while the screens are made again for a new theme or
    /// language: the file, where it is read, how near, and the panel.</summary>
    /// <summary>One place Find Text found: the page, the words around it, and its lines as parts of the page
    /// as it is shown, from its top left.</summary>
    internal sealed record Hit(int Page, string Words, IReadOnlyList<Rect> Parts);

    internal sealed class Reading(PdfFile file, Picked source)
    {
        // The file as it was before each change, and as it was after each one that was undone, with the
        // password that opens it: taking the password off changes that too.
        private readonly Stack<(byte[] Bytes, string? Password)> _undo = [], _redo = [];
        private byte[]? _saved = file.Bytes;

        /// <summary>Made in the app, such as a scan, and in no file until it is saved.</summary>
        internal bool Unsaved
        {
            init { if (value) (_saved, OnDisk, Changed) = (null, null, true); }
        }

        /// <summary>The hash of the file as this document last read or wrote it, or null when it is in no file.</summary>
        internal byte[]? OnDisk { get; private set; } = System.Security.Cryptography.SHA256.HashData(file.Bytes);

        /// <summary>The document as it is now. Each change opens it again with the change in it.</summary>
        internal PdfFile File { get; private set; } = file;

        /// <summary>Where the file came from, and since Save As, where it went.</summary>
        internal Picked Source { get; set; } = source;

        /// <summary>Something was changed since the file was opened or saved.</summary>
        internal bool Changed { get; set; }
        internal int Page { get; set; }
        internal double Zoom { get; set; } = 1;
        internal PanelMode Mode { get; set; } = PanelMode.Pages;

        /// <summary>How the pages are laid out, and the way they were read before the grid, which a page
        /// picked there opens in.</summary>
        internal PageView View { get; set; }
        internal PageView ReadIn { get; set; }

        /// <summary>Two pages side by side face each other as in a book, the cover alone.</summary>
        internal bool Book { get; set; }

        /// <summary>The panel's small pages two to a row, as they are unless one to a row was chosen.</summary>
        internal bool TwoThumbs { get; set; } = true;
        internal bool PanelOpen { get; set; }

        /// <summary>The tool in use, and how it draws. They stay through a change of theme.</summary>
        internal Tool Tool { get; set; }
        internal bool BarOpen { get; set; }
        internal Color Ink { get; set; } = Color.Parse("#DD504B");
        internal Color Marker { get; set; } = Color.Parse("#E8D44B");
        internal double Width { get; set; } = 2;

        /// <summary>How a tool draws now. A highlight lets the words through.</summary>
        internal Pen PenFor(Tool tool) => tool == Tool.Highlight ? new(Marker, Width, 0.35) : new(Ink, Width);

        internal bool CanUndo => _undo.Count > 0;
        internal bool CanRedo => _redo.Count > 0;

        /// <summary>Takes the file a change made.</summary>
        internal void Take(PdfFile changed)
        {
            _undo.Push((File.Bytes, File.Password));
            _redo.Clear();
            Become(changed);
        }

        internal void Undo()
        {
            if (!CanUndo) return;
            _redo.Push((File.Bytes, File.Password));
            var (bytes, password) = _undo.Pop();
            Become(PdfFile.Open(bytes, File.Name, password));
        }

        internal void Redo()
        {
            if (!CanRedo) return;
            _undo.Push((File.Bytes, File.Password));
            var (bytes, password) = _redo.Pop();
            Become(PdfFile.Open(bytes, File.Name, password));
        }

        /// <summary>The words Find Text to Redact marked, checked for in the finished file.</summary>
        internal HashSet<string> RedactWords { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>What Find Text looked for last, what it found, and which of them was gone to. A change to
        /// the file can move the words, so it forgets them.</summary>
        internal string Query { get; set; } = "";
        internal bool MatchCase { get; set; }
        internal IReadOnlyList<Hit> Found { get; set; } = [];
        internal int FoundAt { get; set; } = -1;

        // Undone back to what was saved is no change.
        private void Become(PdfFile file)
        {
            (Found, FoundAt) = ([], -1);
            file.Name = File.Name;
            // The proof is how the document is shown, not part of it, so a change or Undo keeps it.
            file.Proof = File.Proof;
            File = file;
            Changed = !ReferenceEquals(file.Bytes, _saved);
        }

        /// <summary>The file was written as it is now.</summary>
        internal void Kept(byte[] bytes)
        {
            _saved = bytes;
            OnDisk = System.Security.Cryptography.SHA256.HashData(bytes);
            Changed = false;
        }
    }

    /// <summary>An open document over the whole screen: a line at the top with the panel's button, the
    /// document's name and a way to close it, then its pages one under the other, and where in it you are.
    /// One finger scrolls, two fingers zoom, and a double tap zooms in and out again.</summary>
    internal sealed class DocumentView : Grid
    {
        private const double Gap = 10, MostZoom = 5;
        private readonly AppView _app;
        private readonly Reading _reading;
        private readonly DockPanel _head = new() { Height = 56 };
        // A finger moves the pages and the pill says where you are, so there are no bars. Hidden still scrolls.
        private readonly ScrollViewer _scroller = new()
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden,
        };
        private readonly PagesPanel _pages = new() { Gap = Gap, Margin = new(Gap), HorizontalAlignment = HorizontalAlignment.Center };
        private readonly List<PageSlot> _slots = [];
        // The size of each page when the view was made.
        private readonly Size[] _sizes;
        private readonly TextBlock _where;
        private readonly Border _wherePill;
        private readonly Drawing _drawing;
        private readonly SidePanel _panel;
        private readonly Tap _panelButton;
        private readonly TextBlock _name;
        private readonly Grid _body = new() { RowDefinitions = new("*,Auto") };
        // What a finger is drawing, before it is in the file.
        private readonly Canvas _preview = new() { IsHitTestVisible = false, FlowDirection = FlowDirection.LeftToRight };
        private MarkBar? _bar;
        private double _pinchFrom = 1;
        // A view that is being replaced scrolls back to the top as it leaves, which is not the reader's doing.
        // Until its first layout the view has no places for its pages, so it waits to go to the page it was
        // made for.
        private bool _sizing, _ready, _going, _stopped;
        private readonly int _start;
        // Where going to a page put the scroller. Until it moves from there, that page is the one being read,
        // even the last page, which may never reach the middle of the screen.
        private double? _wentTo;

        internal DocumentView(AppView app, Reading reading)
        {
            _app = app;
            _reading = reading;
            _start = reading.Page;
            var k = app.Kit;
            _drawing = new Drawing(() => reading.File, app.Host.Log);
            RowDefinitions = new("Auto,*");

            // The line at the top.
            // The round chevron KillerNotes opens its panel with.
            _panelButton = k.IconButton("right", k.W.Name("TT_ExpandSidebar"), () => ShowPanel(true), 15);
            _panelButton.Width = _panelButton.Height = _panelButton.MinWidth = _panelButton.MinHeight = 42;
            _panelButton.CornerRadius = new(21);
            _panelButton.BorderThickness = new(1);
            _panelButton.BorderBrush = k.Veil(0.3);
            _panelButton.VerticalAlignment = VerticalAlignment.Center;
            _panelButton.Colors(k.Veil(0.09), k.P.Flat("RowHoverBrush"));
            DockPanel.SetDock(_panelButton, Dock.Left);
            _name = k.Text(reading.File.Name, 17, wrap: TextWrapping.NoWrap);
            _name.Margin = new(6, 0);
            (_name.TextTrimming, _name.HorizontalAlignment) = (TextTrimming.CharacterEllipsis, HorizontalAlignment.Left);
            AutomationProperties.SetHeadingLevel(_name, 1);
            ShowHead();
            var top = new Surface
            {
                Child = _head,
                Background = k.Ground("BackgroundBrush"),
                BorderBrush = k.P.Flat("MenuBorderBrush"),
                BorderThickness = new(0, 0, 0, 1),
            };
            top.Cover(k.P);
            Children.Add(top);

            // The pages.
            _sizes = [.. reading.File.Pages];
            for (int i = 0; i < reading.File.Pages.Count; i++)
            {
                var slot = new PageSlot(i);
                AutomationProperties.SetName(slot, k.W.Of("PageOf", i + 1, reading.File.Pages.Count));
                _slots.Add(slot);
                _pages.Children.Add(slot);
            }
            _scroller.Content = _pages;
            _scroller.ScrollChanged += (_, _) => Scrolled();
            _scroller.SizeChanged += (_, e) => { if (_ready && e.WidthChanged) Size(keep: true); };
            _scroller.GestureRecognizers.Add(new PinchGestureRecognizer());
            _scroller.AddHandler(InputElement.PinchEvent, (_, e) => { Zoom(_pinchFrom * e.Scale, draw: false); e.Handled = true; });
            _scroller.AddHandler(InputElement.PinchEndedEvent, (_, _) => { _pinchFrom = _reading.Zoom; Draw(); });
            _scroller.DoubleTapped += (_, _) => { if (!_onField && !ToolOn) Zoom(_reading.Zoom > 1.01 ? 1 : 2.5); };

            _where = k.Text("", 13, "MenuTextBrush", TextWrapping.NoWrap);
            AutomationProperties.SetLiveSetting(_where, AutomationLiveSetting.Polite);
            _wherePill = new Surface
            {
                Child = _where,
                Background = k.Ground("MenuBackgroundBrush"),
                BorderBrush = k.P["MenuBorderBrush"],
                BorderThickness = new(1),
                CornerRadius = new(14),
                Padding = new(12, 4),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                IsHitTestVisible = false,
            };
            ((Surface)_wherePill).Cover(k.P);

            // A swipe in from the edge brings the panel, as the button does.
            var edge = new Border { Width = 18, Background = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Left };
            Point? from = null;
            edge.PointerPressed += (_, e) => from = e.GetPosition(this);
            edge.PointerReleased += (_, _) => from = null;
            edge.PointerMoved += (_, e) =>
            {
                if (from is not { } start) return;
                var now = e.GetPosition(this);
                if (Math.Abs(now.X - start.X) > 40 && Math.Abs(now.X - start.X) > Math.Abs(now.Y - start.Y)) { from = null; ShowPanel(true); }
            };

            // A finger, a pen or a mouse on the pages is looked at before the pages scroll with it.
            _scroller.AddHandler(PointerPressedEvent, Pressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            _scroller.AddHandler(PointerMovedEvent, Moved, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            _scroller.AddHandler(PointerReleasedEvent, Released, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            _scroller.AddHandler(PointerCaptureLostEvent, (_, e) => Lost(e.Pointer.Id), Avalonia.Interactivity.RoutingStrategies.Tunnel);

            _panel = new SidePanel(app, this, reading);
            var sheet = new Panel { Children = { _scroller, _preview, _wherePill, edge } };
            _body.Children.Add(sheet);
            SetRow(_body, 1);
            Children.Add(_body);
            // Over everything, the line at the top too.
            SetRowSpan(_panel, 2);
            Children.Add(_panel);
            ShowPanel(reading.PanelOpen);
            ShowBar(reading.BarOpen && reading.File.CanMark);
            Place();
            MarkFound();
        }

        /// <summary>The name of the button that brings the tools for marks.</summary>
        internal static string MarkName(Words w) => w.Short("TT_DrawTool");

        // The line at the top: the panel's button and the name, and at the end what can be done now. While
        // marks are made that is Undo, Redo and Done, and otherwise the marks' tools and Close.
        private void ShowHead()
        {
            var k = _app.Kit;
            _head.Children.Clear();
            _head.Children.Add(_panelButton);
            var end = new List<Control>();
            if (_reading.BarOpen)
            {
                var done = k.Primary("tick", k.W["Card_EditDone"], () => ShowBar(false));
                (done.HorizontalAlignment, done.VerticalAlignment, done.MinHeight, done.Padding) = (HorizontalAlignment.Right, VerticalAlignment.Center, 40, new(14, 0));
                var undo = k.IconButton("undo", k.W["Lbl_Undo"], Undo, 19);
                var redo = k.IconButton("redo", k.W["Ctx_Redo"], Redo, 19);
                (undo.IsEnabled, redo.IsEnabled) = (_reading.CanUndo, _reading.CanRedo);
                end.AddRange([done, redo, undo]);
            }
            else
            {
                end.Add(k.IconButton("x", k.W.Name("TT_CloseFile"), _app.CloseDocument));
                if (File.CanMark) end.Add(k.IconButton("draw", MarkName(k.W), () => ShowBar(true)));
                end.Add(k.IconButton(ViewIcon(_reading.View), k.W.Name("TT_ViewMode"), ChooseView));
            }
            foreach (var control in end)
            {
                DockPanel.SetDock(control, Dock.Right);
                _head.Children.Add(control);
            }
            _name.Text = File.Name;
            _head.Children.Add(_name);
        }

        /// <summary>The tools for marks, along the bottom. Null while they are put away.</summary>
        internal MarkBar? Bar => _bar;

        /// <summary>Brings the tools for marks, or puts them away.</summary>
        internal void ShowBar(bool open)
        {
            open &= File.CanMark;
            // Marks are made on pages big enough to read, so the grid goes back to how they were read.
            if (open && _reading.View == PageView.Grid) { _reading.View = _reading.ReadIn; if (_ready) Size(keep: true); }
            _reading.BarOpen = open;
            if (open && _reading.Tool == Tool.None) _reading.Tool = Tool.Draw;
            if (_bar != null) _body.Children.Remove(_bar);
            _bar = null;
            if (open)
            {
                _bar = new MarkBar(_app, _reading);
                SetRow(_bar, 1);
                _body.Children.Insert(1, _bar);
            }
            CancelStroke();
            ShowHead();
            Place();
        }

        private bool ToolOn => _reading.BarOpen && _reading.Tool != Tool.None;

        internal PdfFile File => _reading.File;
        internal int Page => _reading.Page;
        internal double ZoomLevel => _reading.Zoom;
        internal IReadOnlyList<PageSlot> Slots => _slots;
        internal SidePanel Panel => _panel;

        /// <summary>Done when every page in sight is drawn.</summary>
        internal Task Drawn => Task.WhenAll(_drawing.Done, _panel.Drawn);

        /// <summary>Keeps clear of what the system draws over.</summary>
        internal void Place()
        {
            var safe = _app.Safe;
            // The bar keeps clear of the navigation bar itself, and the pages end above it.
            double bottom = _bar == null ? safe.Bottom : 0;
            // In full screen the line goes up beside the camera, as in KillerNotes. The buttons fill the room
            // behind the camera, so the name stays before it and loses its end where it is too long.
            _head.Margin = new(6 + safe.Left, _app.HeadTop, 6 + safe.Right, 0);
            _head.Height = Math.Max(56, _app.Hole?.Bottom ?? 0);
            const double start = 6 + 42 + 6;
            _name.MaxWidth = _app.Hole is { } hole ? Math.Max(0, hole.Left - 6 - start - safe.Left) : double.PositiveInfinity;
            _wherePill.Margin = new(0, 0, 0, 14 + bottom);
            _pages.Margin = new(Gap + safe.Left, Gap, Gap + safe.Right, Gap + bottom + 40);
            _bar?.Place(safe, wide: _app.Bounds.Width > _app.Bounds.Height);
            _panel.Place(safe);
        }

        // ---- Size, zoom and drawing ----

        /// <summary>How many pages a row has: two side by side, and in the grid three, or five held sideways.</summary>
        private int Columns => _reading.View switch
        {
            PageView.SideBySide => 2,
            PageView.Grid => _app.Bounds.Width > _app.Bounds.Height ? 5 : 3,
            _ => 1,
        };

        // The pages of a row share the width. One page at a time fits the screen both ways.
        private double Scale
        {
            get
            {
                if (_scroller.Bounds.Width <= 0) return 0;
                int columns = Columns;
                double room = Math.Max(1, _scroller.Bounds.Width - 2 * Gap - _app.Safe.Left - _app.Safe.Right - (columns - 1) * Gap) / columns;
                double scale = room / File.Pages.Max(p => p.Width);
                if (_reading.View == PageView.Single)
                    scale = Math.Min(scale, Math.Max(1, _scroller.Bounds.Height - _pages.Margin.Top - _pages.Margin.Bottom) / File.Pages.Max(p => p.Height));
                return scale * _reading.Zoom;
            }
        }

        /// <summary>Lays the pages out another way, at the page being read.</summary>
        internal void ShowView(PageView view)
        {
            if (view != PageView.Grid) _reading.ReadIn = view;
            else if (_reading.BarOpen) ShowBar(false);
            _reading.View = view;
            _reading.Zoom = _pinchFrom = 1;
            _scroller.Offset = default;
            Size(keep: true);
            ShowHead();
            Views.Keep(_reading);
        }

        /// <summary>Book layout was turned on or off in the side panel: the pages are laid out again where they are.</summary>
        internal void BookChanged()
        {
            Size(keep: true);
            Views.Keep(_reading);
        }

        private static string ViewIcon(PageView view) => view switch
        {
            PageView.Single => "single",
            PageView.SideBySide => "sidebyside",
            PageView.Grid => "grid",
            _ => "continuous",
        };

        private void ChooseView()
        {
            var w = _app.Kit.W;
            Dialogs.List(_app, w.Name("TT_ViewMode"),
                new[] { (PageView.Continuous, "View_Continuous"), (PageView.Single, "View_Single"), (PageView.SideBySide, "View_TwoPageContinuous"), (PageView.Grid, "View_Grid") }
                    .Select(v => (w[v.Item2], (string?)ViewIcon(v.Item1), v.Item1 == _reading.View, (Action)(() => ShowView(v.Item1))))
                    // Book layout is a way of showing two pages, so it brings them side by side when turned on.
                    .Append((w["View_BookMode"], "books", _reading.Book, () =>
                    {
                        _reading.Book = !_reading.Book;
                        ShowView(_reading.Book ? PageView.SideBySide : _reading.View);
                        _panel.Again(rebuild: true);
                    })));
        }

        /// <summary>Gives every page its size for the width of the screen and the zoom.</summary>
        private void Size(bool keep, bool draw = true)
        {
            double scale = Scale;
            if (scale <= 0) return;
            int page = _reading.Page;
            _sizing = true;
            _pages.Columns = Columns;
            _pages.Book = _reading.Book && _reading.View == PageView.SideBySide;
            for (int i = 0; i < _slots.Count; i++)
            {
                (_slots[i].Width, _slots[i].Height) = (Math.Round(File.Pages[i].Width * scale), Math.Round(File.Pages[i].Height * scale));
                _slots[i].IsVisible = _reading.View != PageView.Single || i == page;
            }
            _pages.UpdateLayout();
            _sizing = false;
            if (keep) GoTo(page);
            if (draw) Draw();
        }

        internal void Zoom(double zoom, bool draw = true)
        {
            zoom = Math.Clamp(zoom, 1, MostZoom);
            if (Math.Abs(zoom - _reading.Zoom) < 0.001) return;
            _reading.Zoom = zoom;
            _pinchFrom = zoom;
            int page = _reading.Page;
            double into = _slots.Count == 0 ? 0 : (_scroller.Offset.Y - Top(_slots[page])) / Math.Max(1, _slots[page].Height);
            Size(keep: false, draw: false);
            _scroller.Offset = new(Math.Max(0, (_pages.Bounds.Width - _scroller.Bounds.Width) / 2), Top(_slots[page]) + into * _slots[page].Height);
            if (draw) Draw();
        }

        private double Top(PageSlot slot) => slot.TranslatePoint(default, _pages) is { } at ? at.Y + _pages.Margin.Top : 0;

        /// <summary>Marks what Find Text found, and goes to the one that was chosen, a third of the way down
        /// the screen.</summary>
        internal void ShowFound()
        {
            MarkFound();
            if (_reading.FoundAt >= 0 && _reading.FoundAt < _reading.Found.Count && _reading.Found[_reading.FoundAt] is { Parts.Count: > 0 } chosen)
                GoTo(chosen.Page, chosen.Parts[0].Y);
        }

        private void MarkFound()
        {
            var fill = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(_reading.Marker, 0.45);
            var outline = _app.Kit.P["PrimaryBrush"];
            foreach (var slot in _slots)
                slot.Found([.. _reading.Found.Select((hit, i) => (hit, i)).Where(h => h.hit.Page == slot.Index)
                    .SelectMany(h => h.hit.Parts.Select(part => (part, h.i == _reading.FoundAt)))], fill, outline);
        }

        internal void GoTo(int page, double? part = null)
        {
            if (_slots.Count == 0) return;
            page = Math.Clamp(page, 0, _slots.Count - 1);
            _reading.Page = page;
            _going = true;
            if (_reading.View == PageView.Single)
            {
                for (int i = 0; i < _slots.Count; i++) _slots[i].IsVisible = i == page;
                _pages.UpdateLayout();
            }
            double top = Top(_slots[page]);
            _scroller.Offset = new(_scroller.Offset.X, Math.Max(0, part is { } at ? top + at * _slots[page].Height - _scroller.Bounds.Height / 3 : top - Gap));
            _scroller.UpdateLayout();
            _going = false;
            _wentTo = _scroller.Offset.Y;
            ShowWhere();
            Draw();
        }

        private void Scrolled()
        {
            if (_sizing || _going || !_ready || _stopped) return;
            if (_wentTo is { } went && Math.Abs(_scroller.Offset.Y - went) < 1) { Draw(); return; }
            _wentTo = null;
            // One page at a time: scrolling moves around that page.
            if (_reading.View == PageView.Single) { Draw(); return; }
            // The page in the middle of the screen is the one being read.
            double middle = _scroller.Offset.Y + _scroller.Bounds.Height / 2;
            int page = _reading.Page;
            for (int i = 0; i < _slots.Count; i++)
            {
                double top = Top(_slots[i]);
                if (top > middle) break;
                page = i;
            }
            _reading.Page = page;
            ShowWhere();
            Draw();
        }

        /// <summary>Where the scroller is and where each page starts, for a test that fails.</summary>
        internal string Describe() =>
            $"page {_reading.Page}, offset {_scroller.Offset.Y:0}, extent {_scroller.Extent.Height:0}, viewport {_scroller.Viewport.Height:0}, went to {_wentTo?.ToString("0") ?? "-"}, tops "
            + string.Join(",", _slots.Select(s => Top(s).ToString("0")));

        internal Control CounterPill => _wherePill;

        private void ShowWhere() => _where.Text = _app.Kit.W.Of("PageOf", _reading.Page + 1, _slots.Count);

        /// <summary>Draws what is in sight and next to it, and lets go of what is far away.</summary>
        internal void Draw()
        {
            if (Scale <= 0) return;
            double scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1, screen = Math.Max(1, _scroller.Bounds.Height);
            var wanted = new List<(PageSlot, int)>();
            foreach (var slot in _slots.OrderBy(s => Math.Abs(s.Index - _reading.Page)))
            {
                if (slot.IsNear(_scroller, screen))
                {
                    int width = Math.Min((int)Math.Round(slot.Width * scaling), MostPixels(slot.Index, scaling));
                    if (slot.DrawnWidth != width) wanted.Add((slot, width));
                }
                else if (slot.IsDrawn && !slot.IsNear(_scroller, 3 * screen)) slot.Drop();
            }
            _drawing.Draw(wanted);
        }

        /// <summary>The widest a page is drawn. A letter page at five times on a phone would be over a hundred
        /// megabytes, and two or three are kept near the screen. Past this the picture is stretched.</summary>
        internal int MostPixels(int page, double scaling)
        {
            const double Budget = 8_000_000;   // pixels, 32 MB as BGRA
            double twiceTheScreen = 2 * Math.Max(1, _scroller.Bounds.Width) * scaling;
            double withinBudget = Math.Sqrt(Budget * File.Pages[page].Width / File.Pages[page].Height);
            return Math.Max(1, (int)Math.Min(twiceTheScreen, withinBudget));
        }

        // ---- The panel ----

        internal void ShowPanel(bool open)
        {
            _reading.PanelOpen = open;
            _panel.Show(open);
        }

        /// <summary>Back: the panel closes first, then the tools for marks, then what Find Text marked.</summary>
        internal bool Back()
        {
            if (_reading.PanelOpen) ShowPanel(false);
            else if (_reading.BarOpen) ShowBar(false);
            else if (_reading.Found.Count > 0) { (_reading.Found, _reading.FoundAt) = ([], -1); MarkFound(); }
            else if (_reading.View == PageView.Grid) ShowView(_reading.ReadIn);
            else return false;
            return true;
        }

        // ---- Marks and fields ----

        /// <summary>Where the pages are scrolled to, from the top.</summary>
        internal double Offset => _scroller.Offset.Y;

        /// <summary>Done when the change asked for last is in the file and the pages are drawn from it.</summary>
        internal Task Marking { get; private set; } = Task.CompletedTask;

        // The pointers that are down on the pages, where they are now, and where each went down.
        private readonly Dictionary<long, (Point Now, Point From, PointerType Type)> _down = [];
        private Stroke? _stroke;
        // Two fingers move the pages while a tool is on; the one left after them draws nothing.
        private bool _moving, _waitForAllUp, _onField;
        private Point _middleWas;
        private double _spreadWas;

        private sealed class Stroke(long pointer, PageSlot slot, Tool tool)
        {
            internal long Pointer { get; } = pointer;
            internal PageSlot Slot { get; } = slot;
            internal Tool Tool { get; } = tool;
            internal List<Point> Points { get; } = [];
        }

        private PageSlot? SlotAt(Point at) =>
            _slots.FirstOrDefault(s => s.IsEffectivelyVisible && this.TranslatePoint(at, s) is { } on && new Rect(s.Bounds.Size).Contains(on));

        // A place on a page as parts of its shown width and height.
        private Point Part(PageSlot slot, Point at) =>
            this.TranslatePoint(at, slot) is { } on && slot.Bounds.Width > 0 ? new(on.X / slot.Bounds.Width, on.Y / slot.Bounds.Height) : default;

        private void Pressed(object? sender, PointerPressedEventArgs e)
        {
            var at = e.GetPosition(this);
            var type = e.Pointer.Type;
            _down[e.Pointer.Id] = (at, at, type);
            int fingers = _down.Values.Count(d => d.Type == PointerType.Touch);
            switch (Touches.Decide(type, ToolOn, fingers))
            {
                case Touches.Act.Leave:
                    // Ticking a box twice is not a double tap, which would zoom the box away from the finger.
                    _onField = SlotAt(at) is { } under && File.CanFill && Marks.FieldAt(File, under.Index, Part(under, at)) != null;
                    return;
                case Touches.Act.Move:
                    // The finger that was drawing was the first of two.
                    CancelStroke();
                    _moving = true;
                    (_middleWas, _spreadWas) = Spread();
                    e.PreventGestureRecognition();
                    e.Handled = true;
                    return;
                default:
                    e.PreventGestureRecognition();
                    e.Handled = true;
                    if (_stroke != null || _moving || _waitForAllUp || SlotAt(at) is not { } slot) return;
                    // A pen with no tool chosen draws with the pen.
                    var tool = ToolOn ? _reading.Tool : Tool.Draw;
                    _stroke = new Stroke(e.Pointer.Id, slot, tool);
                    _stroke.Points.Add(Part(slot, at));
                    e.Pointer.Capture(_scroller);
                    ShowStroke();
                    return;
            }
        }

        private void Moved(object? sender, PointerEventArgs e)
        {
            if (!_down.TryGetValue(e.Pointer.Id, out var down)) return;
            var at = e.GetPosition(this);
            _down[e.Pointer.Id] = (at, down.From, down.Type);
            if (_moving)
            {
                var (middle, spread) = Spread();
                _scroller.Offset = new(_scroller.Offset.X - (middle.X - _middleWas.X), _scroller.Offset.Y - (middle.Y - _middleWas.Y));
                if (_spreadWas > 40 && spread > 40 && Math.Abs(spread / _spreadWas - 1) > 0.02)
                {
                    Zoom(_reading.Zoom * spread / _spreadWas, draw: false);
                    _spreadWas = spread;
                }
                _middleWas = middle;
                e.Handled = true;
                return;
            }
            if (_stroke is not { } stroke || stroke.Pointer != e.Pointer.Id) return;
            var part = Part(stroke.Slot, at);
            if (stroke.Points.Count > 0 && Distance(stroke.Points[^1], part, stroke.Slot) < 1.5) return;
            stroke.Points.Add(new(Math.Clamp(part.X, 0, 1), Math.Clamp(part.Y, 0, 1)));
            ShowStroke();
            e.Handled = true;
        }

        private void Released(object? sender, PointerReleasedEventArgs e)
        {
            if (!_down.Remove(e.Pointer.Id, out var down)) return;
            var at = e.GetPosition(this);
            if (_stroke is { } stroke && stroke.Pointer == e.Pointer.Id)
            {
                _stroke = null;
                _preview.Children.Clear();
                e.Pointer.Capture(null);
                e.Handled = true;
                Finish(stroke, Moved(down.From, at));
                return;
            }
            if (_moving)
            {
                e.Handled = true;
                if (_down.Values.Count(d => d.Type == PointerType.Touch) < 2) { _moving = false; _waitForAllUp = _down.Count > 0; Draw(); }
                return;
            }
            if (_down.Count == 0) _waitForAllUp = false;
            // One page at a time turns with a swipe across, when the page is not zoomed in to move around.
            if (_reading.View == PageView.Single && !ToolOn && _reading.Zoom < 1.01
                && Math.Abs(at.X - down.From.X) > 60 && Math.Abs(at.X - down.From.X) > 2 * Math.Abs(at.Y - down.From.Y))
            {
                bool forward = (at.X < down.From.X) == (FlowDirection == FlowDirection.LeftToRight);
                GoTo(_reading.Page + (forward ? 1 : -1));
                return;
            }
            // A page picked in the grid opens in the way pages were read before.
            if (_reading.View == PageView.Grid)
            {
                if (!Moved(down.From, at) && SlotAt(at) is { } picked) { _reading.Page = picked.Index; ShowView(_reading.ReadIn); }
                return;
            }
            // A touch that stayed where it went down opens what is there.
            if (!ToolOn && !Moved(down.From, at) && SlotAt(at) is { } slot) Touched(slot, Part(slot, at));
        }

        private void Lost(long pointer)
        {
            _down.Remove(pointer);
            if (_stroke?.Pointer == pointer) CancelStroke();
            if (_down.Count == 0) (_moving, _waitForAllUp) = (false, false);
        }

        private static bool Moved(Point from, Point to) => Math.Abs(from.X - to.X) > 10 || Math.Abs(from.Y - to.Y) > 10;

        private static double Distance(Point a, Point b, PageSlot slot) =>
            Math.Sqrt(Math.Pow((a.X - b.X) * slot.Bounds.Width, 2) + Math.Pow((a.Y - b.Y) * slot.Bounds.Height, 2));

        private (Point Middle, double Spread) Spread()
        {
            var touches = _down.Values.Where(d => d.Type == PointerType.Touch).Take(2).Select(d => d.Now).ToArray();
            if (touches.Length < 2) return (touches.FirstOrDefault(), 0);
            return (new((touches[0].X + touches[1].X) / 2, (touches[0].Y + touches[1].Y) / 2),
                Math.Sqrt(Math.Pow(touches[0].X - touches[1].X, 2) + Math.Pow(touches[0].Y - touches[1].Y, 2)));
        }

        private void CancelStroke()
        {
            _stroke = null;
            _preview.Children.Clear();
        }

        // What the finger has drawn so far, over the page, until the page has it.
        private void ShowStroke()
        {
            _preview.Children.Clear();
            if (_stroke is not { } stroke || stroke.Tool is Tool.Note or Tool.TextBox || stroke.Slot.TranslatePoint(default, _preview) is not { } corner) return;
            var size = stroke.Slot.Bounds.Size;
            Point On(Point part) => new(corner.X + part.X * size.Width, corner.Y + part.Y * size.Height);
            var pen = _reading.PenFor(stroke.Tool);
            var color = new SolidColorBrush(stroke.Tool == Tool.Eraser ? _app.Kit.P.Color("MutedTextBrush") : pen.Color, stroke.Tool == Tool.Highlight ? 0.35 : 1);
            double thick = Math.Max(1, pen.Width * size.Width / Math.Max(1, File.Pages[stroke.Slot.Index].Width));
            var first = On(stroke.Points[0]);
            var last = On(stroke.Points[^1]);
            var box = new Rect(first, last).Normalize();
            Control shape = stroke.Tool switch
            {
                Tool.Draw or Tool.Eraser => new Avalonia.Controls.Shapes.Polyline
                {
                    Points = [.. stroke.Points.Select(On)], Stroke = color, StrokeThickness = stroke.Tool == Tool.Eraser ? 3 : thick,
                    StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round,
                },
                Tool.Line => new Avalonia.Controls.Shapes.Line { StartPoint = first, EndPoint = last, Stroke = color, StrokeThickness = thick, StrokeLineCap = PenLineCap.Round },
                Tool.Ellipse => new Avalonia.Controls.Shapes.Ellipse { Width = box.Width, Height = box.Height, Stroke = color, StrokeThickness = thick, [Canvas.LeftProperty] = box.X, [Canvas.TopProperty] = box.Y },
                Tool.Highlight => new Border { Width = box.Width, Height = box.Height, Background = color, [Canvas.LeftProperty] = box.X, [Canvas.TopProperty] = box.Y },
                Tool.Underline => new Border { Width = box.Width, Height = 2, Background = color, [Canvas.LeftProperty] = box.X, [Canvas.TopProperty] = box.Bottom - 2 },
                Tool.Strike => new Border { Width = box.Width, Height = 2, Background = color, [Canvas.LeftProperty] = box.X, [Canvas.TopProperty] = box.Center.Y - 1 },
                _ => new Border { Width = box.Width, Height = box.Height, BorderBrush = color, BorderThickness = new(thick), [Canvas.LeftProperty] = box.X, [Canvas.TopProperty] = box.Y },
            };
            _preview.Children.Add(shape);
        }

        // A finished stroke goes into the file. One that went nowhere is a touch.
        private void Finish(Stroke stroke, bool moved)
        {
            int page = stroke.Slot.Index;
            var points = stroke.Points;
            var pen = _reading.PenFor(stroke.Tool);
            switch (stroke.Tool)
            {
                case Tool.Note:
                    _ = MarkCards.Note(_app, text => Change(file => Marks.Note(file, page, points[0], text, _reading.Ink, Marks.NameOnComments)));
                    return;
                case Tool.TextBox:
                    _ = MarkCards.Words(_app, text =>
                    {
                        if (Marks.FontFor(_app.Host.FontFiles, text) is not { } font) { _app.Toast(_app.Kit.W["Err_SaveFailed"]); return; }
                        Change(file => Marks.Text(file, page, points[0], text, _reading.Ink, font));
                    });
                    return;
                case Tool.Eraser:
                    Change(file =>
                    {
                        var hit = points.Select(p => Marks.At(file, page, p, Slop(stroke.Slot))).OfType<KillerPdf.Engine.Documents.PdfCommentInfo>()
                            .DistinctBy(m => m.AnnotationIndex).ToList();
                        return hit.Count == 0 ? null : Marks.Remove(file, hit);
                    });
                    return;
                case Tool.Draw:
                    // A dot is a short stroke.
                    if (points.Count == 1) points.Add(points[0] + new Point(0.002, 0.002));
                    break;
                default:
                    if (!moved) return;
                    break;
            }
            Change(file => Marks.Add(file, page, stroke.Tool, points, pen));
        }

        // How far beside a thin mark a finger may be and still touch it, as a part of the page's width.
        private static double Slop(PageSlot slot) => 12 / Math.Max(1, slot.Bounds.Width);

        // A touch with no tool: a field fills in, a mark opens its card.
        private void Touched(PageSlot slot, Point at)
        {
            var file = File;
            int page = slot.Index;
            var field = Marks.FieldAt(file, page, at);
            var role = field != null && file.CanMark && !Marks.IsReadOnly(field) ? Marks.ToSign(file, field) : Services.FormFillRole.None;
            if (role != Services.FormFillRole.None)
            {
                // What it was signed with lies on the field and answers first.
                if (Marks.At(file, page, at, 0) == null) { _app.Show(new SignaturesPage(_app, field)); return; }
            }
            else if (file.CanFill && field != null && field.FieldKind != KillerPdf.Engine.Documents.PdfFormFieldKind.Signature
                && !Marks.IsReadOnly(field) && !Marks.IsPushButton(field))
            {
                if (field.FieldKind == KillerPdf.Engine.Documents.PdfFormFieldKind.Button) Change(f => Marks.Tick(f, field));
                else if (field.FieldKind == KillerPdf.Engine.Documents.PdfFormFieldKind.Choice && field.Options.Count > 0)
                    MarkCards.Choice(_app, field, value => Change(f => Marks.Fill(f, field, value, text => Marks.FontFor(_app.Host.FontFiles, text))));
                else if (field.FieldKind == KillerPdf.Engine.Documents.PdfFormFieldKind.Text)
                    _ = MarkCards.Field(_app, field, value => Change(f => Marks.Fill(f, field, value, text => Marks.FontFor(_app.Host.FontFiles, text))),
                        Marks.CanEdit(file.Document) ? () => _ = Deleted(field.FieldName) : null);
                return;
            }
            // A button acts on a touch, never by itself. A mark that lies on it answers first.
            if (field != null && Marks.IsPushButton(field) && !Marks.IsReadOnly(field) && Marks.At(file, page, at, 0) == null)
            {
                Press(file, field, page);
                return;
            }
            if (file.CanMark && Marks.At(file, page, at, Slop(slot)) is { } mark)
                MarkCards.Mark(_app, mark,
                    text => Change(f => Marks.Comment(f, mark, text, Marks.NameOnComments)),
                    () => Change(f => Marks.RemoveComment(f, mark)));
            // As on Windows, a mark that lies on a link comes first.
            else if (Marks.LinkAt(file, page, at, Slop(slot)) is { } link)
            {
                if (link.DestinationPageIndex is { } to) GoTo(to);
                else Following = Follow(link.Uri!);
            }
        }

        // What a form button asks for, by the desktop's rules: an address goes the way of a link, a page is shown,
        // and a reset clears the fields it names in one change, which Undo takes back. Anything else, such as a
        // script or sending the form, is not run, and the button only says so.
        private void Press(PdfFile file, KillerPdf.Engine.Documents.PdfFormWidgetInfo field, int page)
        {
            IReadOnlyList<KillerPdf.Engine.Documents.PdfFormButtonStep> steps;
            try { steps = new KillerPdf.Engine.Documents.PdfLinkReader(file.Document).ReadButtonSteps(page, field.AnnotationIndex); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { steps = []; }
            if (steps.Count == 0) return;
            if (Services.FormButtons.ToRun(steps) is not { } run) { _app.Toast(_app.Kit.W["FormButton_Unsupported"]); return; }
            foreach (var step in run)
            {
                if (step.Kind == KillerPdf.Engine.Documents.PdfFormButtonStepKind.OpenUri) Following = Follow(step.Uri!);
                else if (step.Kind == KillerPdf.Engine.Documents.PdfFormButtonStepKind.ResetForm)
                {
                    if (!file.CanFill || step.Fields.Count == 0) continue;
                    Change(f =>
                    {
                        var editor = new KillerPdf.Engine.Editing.PdfIncrementalPageEditor(f.Document);
                        foreach (string name in step.Fields) editor.ResetFormField(name);
                        return Marks.Totals(editor.Build());
                    });
                    _app.Toast(_app.Kit.W["FormButton_Reset"]);
                }
                else if (Services.FormButtons.PageAfter(step, page, file.Pages.Count) is int to) GoTo(to);
            }
        }

        /// <summary>Done when the system has taken the last link, or turned it down.</summary>
        internal Task Following { get; private set; } = Task.CompletedTask;

        // Only web and mail addresses leave the app, by the desktop's rule. A PDF can hold any address, also
        // one that starts a program.
        private async Task Follow(string address)
        {
            var w = _app.Kit.W;
            if (Services.ExternalLink.LaunchTarget(address) is not { } target) { _app.Toast(w["LinkBlocked"] + " " + address); return; }
            try
            {
                if (await _app.Visit(new Uri(target))) return;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { _app.Host.Log(ex); }
            _app.Toast(w["LinkOpenFailed"]);
        }

        private async Task Deleted(string name)
        {
            await Change(f => new KillerPdf.Engine.Editing.PdfIncrementalPageEditor(f.Document).RemoveFormField(name).Build());
            _app.Toast(_app.Kit.W.Of("St_FormFieldDeleted", name));
        }

        /// <summary>Makes a change on another thread and shows the file it made. A change that makes nothing,
        /// such as an eraser that touched no mark, changes nothing.</summary>
        internal Task Change(Func<PdfFile, byte[]?> change) => Marking = Finished(Marking, change);

        // What a change takes out leaves the file with it. A signed file keeps it, since writing it again would
        // break the signature, and then the phone says so, after the change's own message.
        private async Task Finished(Task before, Func<PdfFile, byte[]?> change)
        {
            var outcome = PdfRemovalOutcome.NothingRemoved;
            await Changed(before, file =>
            {
                if (change(file) is not { } bytes) return null;
                outcome = PdfRevisionConsolidation.FinishEdit(file.Bytes, bytes, file.Password, out byte[] finished);
                return file.With(finished);
            });
            if (outcome == PdfRemovalOutcome.StillInside)
                Avalonia.Threading.Dispatcher.UIThread.Post(() => _app.Toast(_app.Kit.W["Removed_Stays"]), Avalonia.Threading.DispatcherPriority.Background);
        }

        /// <summary>A change that makes a file opened another way, such as one with its password taken off.</summary>
        internal Task Replace(Func<PdfFile, PdfFile?> change) => Marking = Changed(Marking, change);

        // One change after the other, each on the file the one before made.
        private async Task Changed(Task before, Func<PdfFile, PdfFile?> change)
        {
            await before;
            var file = File;
            try
            {
                var made = await Task.Run(() => change(file));
                if (made == null || _stopped || !ReferenceEquals(file, File)) return;
                _reading.Take(made);
                Again();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _app.Host.Log(ex);
                _app.Toast(_app.Kit.W["Err_SaveFailed"] + " " + ex.Message);
            }
        }

        internal void Undo() => Step(_reading.Undo);
        internal void Redo() => Step(_reading.Redo);

        private void Step(Action step)
        {
            try { step(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { _app.Host.Log(ex); return; }
            Again();
        }

        // Every page in sight is drawn again from the file as it is now. What is shown stays until then.
        // Pages that were added, taken out, moved or turned need places of other sizes, so the view is made
        // again around the page being read.
        /// <summary>Draws every page again, as when the way pages are shown changed.</summary>
        internal void Repaint() => Again();

        private void Again()
        {
            if (_slots.Count != File.Pages.Count || _slots.Any(s => _sizes[s.Index] != File.Pages[s.Index]))
            {
                _reading.Page = Math.Clamp(_reading.Page, 0, File.Pages.Count - 1);
                _app.ShowReading();
                return;
            }
            foreach (var slot in _slots) slot.Stale();
            MarkFound();
            _panel.Again();
            ShowHead();
            Draw();
        }

        internal void Stop()
        {
            _stopped = true;
            _drawing.Stop();
            _panel.Stop();
        }

        protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            Dispatcher.UIThread.Post(() =>
            {
                if (_stopped || _ready) return;
                Size(keep: false);
                _ready = true;
                GoTo(_start);
            }, DispatcherPriority.Loaded);
        }

        /// <summary>Keys of a real keyboard.</summary>
        internal bool Key(KeyEventArgs e)
        {
            bool control = e.KeyModifiers == KeyModifiers.Control;
            switch (e.Key)
            {
                case Avalonia.Input.Key.OemPlus or Avalonia.Input.Key.Add when control: Zoom(_reading.Zoom * 1.25); return true;
                case Avalonia.Input.Key.OemMinus or Avalonia.Input.Key.Subtract when control: Zoom(_reading.Zoom / 1.25); return true;
                case Avalonia.Input.Key.D0 or Avalonia.Input.Key.NumPad0 when control: Zoom(1); return true;
                case Avalonia.Input.Key.W when control: _app.CloseDocument(); return true;
                case Avalonia.Input.Key.S when control: _app.Save(); return true;
                case Avalonia.Input.Key.P when control: _app.Print(); return true;
                case Avalonia.Input.Key.F when control: _app.Show(new FindPage(_app)); return true;
                case Avalonia.Input.Key.G when control: _app.Show(new GoToPage(_app)); return true;
                case Avalonia.Input.Key.S when e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift): _app.SaveAs(); return true;
                case Avalonia.Input.Key.F9: ShowPanel(!_reading.PanelOpen); return true;
                case Avalonia.Input.Key.PageDown: GoTo(_reading.Page + 1); return true;
                case Avalonia.Input.Key.PageUp: GoTo(_reading.Page - 1); return true;
                case Avalonia.Input.Key.Home when control: GoTo(0); return true;
                case Avalonia.Input.Key.End when control: GoTo(_slots.Count - 1); return true;
                default: return false;
            }
        }
    }

    /// <summary>The panel that comes in from the side. It has four ways to be: the pages small, the
    /// documents opened last, the document's outline, and what can be done. Four buttons at its foot switch
    /// between them, and the new one slides in from the side of its button.</summary>
    internal sealed class SidePanel : Panel
    {
        private static readonly (PanelMode Mode, string Icon)[] Modes =
            [(PanelMode.Pages, "pages"), (PanelMode.Recent, "recent"), (PanelMode.Outline, "outline"), (PanelMode.Tools, "tools")];

        private readonly AppView _app;
        private readonly DocumentView _view;
        private readonly Reading _reading;
        private readonly Border _veil = new() { Background = new SolidColorBrush(Colors.Black, 0.45) };
        private readonly Border _sheet;
        private readonly TextBlock _title;
        private readonly Panel _content = new() { ClipToBounds = true };
        private readonly Grid _modes = new() { ColumnDefinitions = new("*,*,*,*"), Height = 60 };
        private readonly Border _foot;
        private readonly Border _top;
        private ScrollViewer? _thumbScroller;
        private readonly List<PageSlot> _thumbs = [];
        private readonly Drawing _drawing;
        private const int ThumbWidth = 120, WideThumbWidth = 220;
        private readonly Tap _thumbsButton, _bookButton, _about, _close;
        private readonly Border _head;
        private const double RailWidth = 50, HeadButton = 44;

        internal SidePanel(AppView app, DocumentView view, Reading reading)
        {
            _app = app;
            _view = view;
            _reading = reading;
            var k = app.Kit;
            _drawing = new Drawing(() => reading.File, app.Host.Log);
            _veil.Tapped += (_, _) => view.ShowPanel(false);
            _title = k.Text("", 15, "MutedTextBrush", TextWrapping.NoWrap);
            _title.Margin = new(14, 0, 14, 6);
            AutomationProperties.SetHeadingLevel(_title, 2);
            // The app's name at the top, as in KillerNotes; on a narrow screen it gets smaller, never cut off.
            var brand = new Viewbox
            {
                StretchDirection = StretchDirection.DownOnly,
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = k.Brand(48, 20, 9),
            };
            // Tapping it opens About, as in KillerNotes.
            var about = _about = k.Button(brand, k.W.Name("TT_About"), () => app.Show(new AboutPage(app)));
            // At the edge, also where a camera limits its width.
            (about.HorizontalAlignment, about.HorizontalContentAlignment) = (HorizontalAlignment.Left, HorizontalAlignment.Left);
            (about.Padding, about.Margin) = (new(2, 0), new(0, 0, 6, 0));
            _thumbsButton = k.Button(new Panel(), k.W["Sidebar_TwoPageThumbnails"], () =>
            {
                _reading.TwoThumbs = !_reading.TwoThumbs;
                Views.Keep(_reading);
                Choose(PanelMode.Pages, slide: false);
            }, 44);
            _thumbsButton.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(_thumbsButton, Dock.Right);
            // Book layout beside it, as on the desktop's card for the small pages. It lays out the pages being read
            // too, and leaves the way they are read alone.
            _bookButton = k.Button(new Panel(), k.W["View_BookMode"], () =>
            {
                _reading.Book = !_reading.Book;
                view.BookChanged();
                Choose(PanelMode.Pages, slide: false);
            }, 44);
            _bookButton.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(_bookButton, Dock.Right);
            var head = _head = new Border { Height = 52, Margin = new(12, 0, 0, 0), Child = new DockPanel { Children = { _thumbsButton, _bookButton, about } } };
            _top = new Border { Child = new StackPanel { Children = { head, _title } } };
            _foot = new Border { Child = _modes, BorderBrush = k.P.Flat("MenuBorderBrush"), BorderThickness = new(0, 1, 0, 0) };

            // The icon rail on the inner edge, as in KillerNotes: the chevron that puts the panel away at the
            // top, the tools at the foot.
            var close = _close = k.IconButton("left", k.W.Name("TT_CollapseSidebar"), () => view.ShowPanel(false), 15);
            close.VerticalAlignment = VerticalAlignment.Top;
            void Then(Action action) { view.ShowPanel(false); action(); }
            // The desktop sidebar rail's icons, in its order (Shell/MainWindow.xaml, SidebarRailStack), without
            // the split pane and the keyboard shortcuts, which a phone has no use for.
            var tools = new List<(string Icon, string Name, Action Action)>
            {
                ("pages", k.W["Rail_Pages"], () => Choose(PanelMode.Pages)),
                ("outline", k.W["Rail_Outline"], () => Choose(PanelMode.Outline)),
                ("comments", k.W["Rail_Comments"], () => Then(() => app.Show(new CommentsPage(app)))),
                ("attach", k.W["Rail_Attachments"], () => Then(() => app.Show(new AttachmentsPage(app)))),
                ("layers", k.W["Rail_Layers"], () => Then(() => app.Show(new LayersPage(app)))),
                ("fingerprint", k.W["Rail_Signatures"], () => Then(() => app.Show(new SignPage(app)))),
                ("tools", k.W["Rail_DocumentTools"], () => Choose(PanelMode.Tools)),
                ("info", k.W.Name("TT_DocInfo"), () => Then(() => app.Show(new InfoPage(app)))),
            };
            tools.Add(("language", k.W["Language"], () => Dialogs.Language(app)));
            tools.Add(("theme", k.W["Theme"], () => Dialogs.Theme(app)));
            tools.Add(("settings", k.W["Settings_Title"], () => Then(() => app.Show(new SettingsPage(app)))));
            var rail = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
            foreach (var (icon, name, action) in tools) rail.Children.Add(k.IconButton(icon, name, action, 21, 46));

            var all = new Grid { ColumnDefinitions = new($"*,{RailWidth}"), RowDefinitions = new("Auto,*,Auto") };
            void Put(Control control, int row, int column, int rows = 1) { Grid.SetRow(control, row); Grid.SetColumn(control, column); Grid.SetRowSpan(control, rows); all.Children.Add(control); }
            Put(_top, 0, 0);
            Put(close, 0, 1);
            Put(_content, 1, 0);
            Put(_foot, 2, 0);
            Put(new Scroller(rail) { VerticalAlignment = VerticalAlignment.Bottom }, 1, 1, 2);
            var sheet = new Surface
            {
                Child = all,
                Background = k.Ground("PaneBrush"),
                BorderBrush = k.P.Flat("MenuBorderBrush"),
                BorderThickness = new(0, 0, 1, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            sheet.Cover(k.P);
            _sheet = sheet;
            Children.AddRange([_veil, _sheet]);
            // A swipe back toward the edge puts it away.
            Point? from = null;
            _sheet.PointerPressed += (_, e) => from = e.GetPosition(this);
            _sheet.PointerReleased += (_, _) => from = null;
            _sheet.PointerMoved += (_, e) =>
            {
                if (from is not { } start) return;
                var now = e.GetPosition(this);
                if (start.X - now.X > 60 && Math.Abs(start.X - now.X) > 2 * Math.Abs(now.Y - start.Y)) { from = null; view.ShowPanel(false); }
            };
            SizeChanged += (_, _) => _sheet.Width = Math.Min(340, Math.Max(0, Bounds.Width * 0.86));
            Choose(reading.Mode, slide: false);
        }

        internal PanelMode Mode => _reading.Mode;
        internal Task Drawn => _drawing.Done;
        internal IReadOnlyList<PageSlot> Thumbs => _thumbs;

        internal void Place(Thickness safe)
        {
            // The panel covers the whole screen, the title line too, so it keeps clear of the status bar itself.
            // In full screen its head goes up beside the camera, as in KillerNotes: the wordmark gets smaller to
            // end before it and the buttons stand after it. A camera over the chevron leaves no room, so the
            // head stays down.
            double end = Math.Min(340, Math.Max(0, _app.Bounds.Width * 0.86)) - 1 - RailWidth, top = _app.HeadTop;
            double room = double.PositiveInfinity, thumbsGap = 0, bookGap = 0;
            if (_app.Hole is { } hole && hole.Left < end + RailWidth)
            {
                if (hole.Right > end) top = safe.Top;
                else
                {
                    room = Math.Max(0, hole.Left - safe.Left - 12 - 4);
                    if (hole.Right > end - HeadButton) thumbsGap = end - hole.Left;
                    else if (hole.Right > end - 2 * HeadButton) bookGap = Math.Max(0, end - HeadButton - hole.Left);
                }
            }
            _top.Padding = new(safe.Left, top, 0, 0);
            _head.Height = Math.Max(52, top == safe.Top ? 0 : _app.Hole?.Bottom ?? 0);
            _close.Margin = new(0, top + 4, 0, 0);
            _about.MaxWidth = room;
            _thumbsButton.Margin = new(0, 0, thumbsGap, 0);
            _bookButton.Margin = new(0, 0, bookGap, 0);
            _foot.Padding = new(safe.Left, 0, 0, safe.Bottom);
        }

        internal void Show(bool open)
        {
            IsVisible = open;
            if (open) Choose(_reading.Mode, slide: false);
            else _drawing.Stop();
        }

        internal void Stop() => _drawing.Stop();

        /// <summary>The document changed: the small pages are drawn again.</summary>
        internal void Again(bool rebuild = false)
        {
            if (rebuild && _reading.Mode == PanelMode.Pages) { Choose(PanelMode.Pages, slide: false); return; }
            foreach (var thumb in _thumbs) thumb.Stale();
            DrawThumbs();
        }

        // Beside the wordmark while the small pages show: two to a row, or one bigger.
        private void ShowThumbsButton()
        {
            var k = _app.Kit;
            _thumbsButton.IsVisible = _reading.Mode == PanelMode.Pages;
            _thumbsButton.Content = k.Icon(_reading.TwoThumbs ? "sidebyside" : "continuous", 20);
            AutomationProperties.SetItemStatus(_thumbsButton, _reading.TwoThumbs ? k.W["Phone_Chosen"] : "");
            // One page to a row has nothing to face, so book layout shows only with two. It is solid while on.
            bool on = _reading.Book;
            _bookButton.IsVisible = _thumbsButton.IsVisible && _reading.TwoThumbs;
            _bookButton.Content = k.Icon("books", 20, on ? k.OnPrimary : "TextBrush");
            if (on) _bookButton.Colors(k.P.Fill, k.P.Fill);
            else _bookButton.Colors(null, k.Veil(0.14));
            AutomationProperties.SetItemStatus(_bookButton, on ? k.W["Phone_Chosen"] : "");
        }

        /// <summary>Switches the panel to one of its four ways.</summary>
        internal void Choose(PanelMode mode, bool slide = true)
        {
            int from = Array.FindIndex(Modes, m => m.Mode == _reading.Mode), to = Array.FindIndex(Modes, m => m.Mode == mode);
            _reading.Mode = mode;
            var k = _app.Kit;
            _modes.Children.Clear();
            for (int i = 0; i < Modes.Length; i++)
            {
                var (each, icon) = Modes[i];
                bool chosen = each == mode;
                var face = new StackPanel
                {
                    Spacing = 5,
                    Children =
                    {
                        k.Icon(icon, 22, chosen ? "PrimaryBrush" : "MutedTextBrush"),
                        new Border { Height = 3, Width = 22, CornerRadius = new(1.5), Background = chosen ? k.P["PrimaryBrush"] : Brushes.Transparent },
                    },
                };
                var button = k.Button(face, Called(each), () => Choose(each));
                button.HorizontalAlignment = HorizontalAlignment.Stretch;
                if (chosen) AutomationProperties.SetItemStatus(button, k.W["Phone_Chosen"]);
                Grid.SetColumn(button, i);
                _modes.Children.Add(button);
            }
            _title.Text = Called(mode);
            ShowThumbsButton();
            _drawing.Stop();
            _thumbs.Clear();
            _thumbScroller = null;
            var made = mode switch
            {
                PanelMode.Pages => Pages(),
                PanelMode.Recent => Recent(),
                PanelMode.Outline => Outline(),
                _ => Tools(),
            };
            _content.Children.Clear();
            _content.Children.Add(made);
            if (slide && AppView.Moves && from != to) SlideIn(made, to > from);
            if (mode == PanelMode.Pages) Dispatcher.UIThread.Post(DrawThumbs, DispatcherPriority.Loaded);
        }

        // The new way comes in from the side of the button that was tapped.
        private void SlideIn(Control made, bool fromEnd)
        {
            made.Opacity = 0;
            made.RenderTransform = TransformOperations.Parse(fromEnd ? "translateX(48px)" : "translateX(-48px)");
            made.Transitions =
            [
                new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(180) },
                new TransformOperationsTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(220), Easing = new Avalonia.Animation.Easings.CubicEaseOut() },
            ];
            Dispatcher.UIThread.Post(() => { made.Opacity = 1; made.RenderTransform = TransformOperations.Identity; }, DispatcherPriority.Render);
        }

        private string Called(PanelMode mode) => mode switch
        {
            PanelMode.Pages => _app.Kit.W["Rail_Pages"],
            PanelMode.Recent => _app.Kit.W.Name("TT_RecentFiles"),
            PanelMode.Outline => _app.Kit.W["Rail_Outline"],
            _ => _app.Kit.W["Rail_DocumentTools"],
        };

        private ScrollViewer List(Control inside) => new Scroller(new Border { Child = inside, Padding = new(8, 4, 8, 12) });

        private Control Empty(string text)
        {
            var said = _app.Kit.Text(text, 15, "MutedTextBrush");
            (said.Margin, said.TextAlignment, said.VerticalAlignment) = (new(18, 24), TextAlignment.Center, VerticalAlignment.Top);
            return said;
        }

        // ---- The pages small ----

        private Control Pages()
        {
            var k = _app.Kit;
            // Two to a row face each other as the pages do when book layout is on.
            bool two = _reading.TwoThumbs;
            var grid = new PagesPanel { Columns = two ? 2 : 1, Gap = 10, Book = two && _reading.Book, HorizontalAlignment = HorizontalAlignment.Center };
            int across = two ? ThumbWidth : WideThumbWidth;
            var file = _reading.File;
            double widest = file.Pages.Max(p => p.Width);
            for (int i = 0; i < file.Pages.Count; i++)
            {
                int page = i;
                var thumb = new PageSlot(i) { Width = Math.Round(across * file.Pages[i].Width / widest) };
                thumb.Height = Math.Min(across * 1.6, file.HeightAt(i, (int)thumb.Width));
                bool current = i == _reading.Page;
                var frame = new Border
                {
                    Child = thumb,
                    BorderThickness = new(2),
                    BorderBrush = current ? k.P["PrimaryBrush"] : Brushes.Transparent,
                    Padding = new(2),
                    HorizontalAlignment = HorizontalAlignment.Center,
                };
                var number = k.Text((i + 1).ToString(System.Globalization.CultureInfo.CurrentCulture), 13, current ? "PrimaryBrush" : "MutedTextBrush", TextWrapping.NoWrap);
                number.HorizontalAlignment = HorizontalAlignment.Center;
                var button = k.Button(new StackPanel { Spacing = 4, Children = { frame, number } }, k.W.Of("PageOf", i + 1, file.Pages.Count), () => Go(page), 0);
                button.Padding = new(2);
                if (current) AutomationProperties.SetItemStatus(button, k.W["Phone_Chosen"]);
                _thumbs.Add(thumb);
                grid.Children.Add(button);
            }
            var scroller = List(grid);
            scroller.ScrollChanged += (_, _) => DrawThumbs();
            _thumbScroller = scroller;
            return scroller;
        }

        private void DrawThumbs()
        {
            if (_thumbScroller is not { } scroller || !IsVisible) return;
            double scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1, screen = Math.Max(1, scroller.Bounds.Height);
            var wanted = new List<(PageSlot, int)>();
            foreach (var thumb in _thumbs)
            {
                if (thumb.IsNear(scroller, screen / 2))
                {
                    int width = (int)Math.Round(thumb.Width * scaling);
                    if (thumb.DrawnWidth != width) wanted.Add((thumb, width));
                }
                else if (thumb.IsDrawn && !thumb.IsNear(scroller, 3 * screen)) thumb.Drop();
            }
            _drawing.Draw(wanted);
        }

        private void Go(int page)
        {
            _view.ShowPanel(false);
            _view.GoTo(page);
        }

        // ---- The documents opened last ----

        private Control Recent()
        {
            var k = _app.Kit;
            var recent = Recents.All;
            if (recent.Count == 0) return Empty(k.W["Menu_RecentNone"]);
            var list = new StackPanel();
            foreach (var (name, bookmark) in recent)
            {
                bool current = bookmark == _reading.Source.Bookmark;
                list.Children.Add(k.Row(name, () => { _view.ShowPanel(false); if (!current) _app.Reopen(name, bookmark); }, "document", isChosen: current));
            }
            return List(list);
        }

        // ---- The outline ----

        private Control Outline()
        {
            var k = _app.Kit;
            // As on the desktop, an outline can be edited where the file can.
            bool editable = Marks.CanEdit(_reading.File.Document);
            var adding = k.Row(k.W["Ctx_BmAdd"], () => _ = OutlineEditing.Add(_app, null), "plus");
            if (_reading.File.Outline.Count == 0)
                return editable ? List(new StackPanel { Children = { Empty(k.W["Phone_NoOutline"]), adding } }) : Empty(k.W["Phone_NoOutline"]);
            var list = new StackPanel();
            void Add(IReadOnlyList<PdfBookmarkInfo> items, int level)
            {
                foreach (var item in items)
                {
                    string title = string.IsNullOrWhiteSpace(item.Title) ? k.W["Outline_Untitled"] : item.Title;
                    var row = k.Row(title, () => { if (item.DestinationPageIndex is { } page) Go(page); });
                    row.IsEnabled = item.DestinationPageIndex != null;
                    if (!editable) { row.Margin = new(level * 16, 0, 0, 0); list.Children.Add(row); }
                    else
                    {
                        // The bookmark's menu beside it, so a tap on the row still goes to its page.
                        var more = k.IconButton("more", title + ": " + k.W["CustomizeToolbar_More"], () => Dialogs.List(_app, title, OutlineEditing.Actions(_app, item)), 18);
                        var line = new Grid { ColumnDefinitions = new("*,Auto"), Margin = new(level * 16, 0, 0, 0), Children = { row } };
                        Grid.SetColumn(more, 1);
                        line.Children.Add(more);
                        list.Children.Add(line);
                    }
                    Add(item.Children, level + 1);
                }
            }
            Add(_reading.File.Outline, 0);
            if (editable)
            {
                list.Children.Add(adding);
                list.Children.Add(k.Row(k.W["Ctx_BmDeleteAll"], () => _ = OutlineEditing.DeleteAll(_app), "trash"));
            }
            return List(list);
        }

        // ---- What can be done ----

        // Only what works today. Each tool comes in with the slice that builds its screen.
        private Control Tools()
        {
            var k = _app.Kit;
            var list = new StackPanel
            {
                Children =
                {
                    k.Row(k.W.Name("TT_Open"), () => { _view.ShowPanel(false); _app.Open(); }, "open"),
                    k.Row(k.W["KS_NewBlank"], () => { _view.ShowPanel(false); _app.Show(new BlankPage(_app)); }, "blank"),
                    k.Row(k.W.Name("TT_Save"), () => { _view.ShowPanel(false); _app.Save(); }, "save"),
                    k.Row(k.W.Name("TT_SaveAs"), () => { _view.ShowPanel(false); _app.SaveAs(); }, "saveas"),
                    k.Row(k.W.Name("TT_Search"), () => { _view.ShowPanel(false); _app.Show(new FindPage(_app)); }, "search"),
                    k.Row(k.W.Name("TT_GoToPage"), () => { _view.ShowPanel(false); _app.Show(new GoToPage(_app)); }, "page"),
                },
            };
            if (_reading.File.CanArrange)
                list.Children.Add(k.Row(k.W["Phone_ArrangePages"], () => { _view.ShowPanel(false); _app.Show(new PagesPage(_app)); }, "pages"));
            if (Marks.CanMark(_reading.File.Document))
            {
                list.Children.Add(k.Row(k.W["Lbl_Signature"], () => { _view.ShowPanel(false); _app.Show(new SignaturesPage(_app)); }, "signature"));
                list.Children.Add(k.Row(k.W.Name("Lbl_Image"), () => { _view.ShowPanel(false); _ = PlacePage.Picture(_app); }, "image"));
                list.Children.Add(k.Row(k.W["TStamp_Section"], () => { _view.ShowPanel(false); _app.Show(new TextStampsPage(_app)); }, "stamp"));
                list.Children.Add(k.Row(k.W["Lbl_Measure"], () => { _view.ShowPanel(false); _app.Show(new MeasurePage(_app)); }, "measure"));
                list.Children.Add(k.Row(k.W["TT_ClearAnnotations"], () => { _view.ShowPanel(false); _ = Clearing.All(_app); }, "eraser"));
            }
            if (Marks.CanEdit(_reading.File.Document))
            {
                list.Children.Add(k.Row(k.W["Stamp_Suffix"], () => { _view.ShowPanel(false); _app.Show(new StampPage(_app)); }, "numbers"));
                list.Children.Add(k.Row(k.W["Phone_Bates"], () => { _view.ShowPanel(false); _app.Show(new BatesPage(_app)); }, "numbers"));
                list.Children.Add(k.Row(k.W["Lbl_Redact"], () => { _view.ShowPanel(false); _app.Show(new RedactPage(_app)); }, "redact"));
                list.Children.Add(k.Row(k.W["Lbl_Crop"], () => { _view.ShowPanel(false); Cropping.Show(_app); }, "crop"));
                list.Children.Add(k.Row(k.W["KS_FormField"], () => { _view.ShowPanel(false); Fields.Show(_app); }, "textbox"));
                list.Children.Add(k.Row(k.W["Tf_Suffix"], () => { _view.ShowPanel(false); _app.Show(new TransformPage(_app)); }, "transform"));
            }
            list.Children.Add(k.Row(k.W["Sign_Name"], () => { _view.ShowPanel(false); _app.Show(new SignPage(_app)); }, "fingerprint"));
            if (_app.Host.Print != null)
                list.Children.Add(k.Row(k.W.Name("TT_Print"), () => { _view.ShowPanel(false); _app.Print(); }, "print"));
            if (_app.Host.Reader != null)
                list.Children.Add(k.Row(k.W["Lbl_Ocr"], () => { _view.ShowPanel(false); _app.Show(new OcrPage(_app)); }, "ocr"));
            list.Children.Add(k.Row(k.W["DocInfo_Suffix"], () => { _view.ShowPanel(false); _app.Show(new InfoPage(_app)); }, "info"));
            // A file has one password or none: it is protected, or the password can be taken off.
            if (_reading.File.Document.IsEncrypted)
                list.Children.Add(k.Row(k.W["Menu_RemovePassword"], () => { _view.ShowPanel(false); _ = Unprotect.Run(_app); }, "unlock"));
            else
                list.Children.Add(k.Row(k.W.Short("Menu_ProtectDocument"), () => { _view.ShowPanel(false); _app.Show(new ProtectPage(_app)); }, "lock"));
            list.Children.Add(k.Row(k.W.Short("Menu_ReduceSize"), () => { _view.ShowPanel(false); _app.Show(new ReducePage(_app)); }, "shrink"));
            list.Children.Add(k.Row(k.W["Dlg_SaveFlattened"], () => { _view.ShowPanel(false); _app.Show(new FlattenPage(_app)); }, "flatten"));
            list.Children.Add(k.Row(k.W.Short("Menu_CompressZip"), () => { _view.ShowPanel(false); _ = FileTiles.Zip(_app); }, "shrink"));
            list.Children.Add(k.Row(k.W.Short("Menu_ExportImages"), () => { _view.ShowPanel(false); _app.Show(new ExportImagesPage(_app)); }, "saveas"));
            list.Children.Add(k.Row(k.W.Short("Menu_ExportDocument"), () => { _view.ShowPanel(false); _app.Show(new ExportDocumentPage(_app)); }, "saveas"));
            list.Children.Add(k.Row(k.W.Short("Menu_Import"), () => { _view.ShowPanel(false); _ = FileTiles.Import(_app); }, "open"));
            // The desktop's Document tools: navigation, then the reports.
            void Tool(string key, string icon, Action show) => list.Children.Add(k.Row(k.W[key], () => { _view.ShowPanel(false); show(); }, icon));
            bool editable = Marks.CanEdit(_reading.File.Document);
            Tool("DocumentTools_NavigationAudit", "outline", () => _app.Show(new NavigationAuditPage(_app)));
            if (editable)
            {
                Tool("DocumentTools_AutoBookmarks", "outline", () => _app.Show(new AutoBookmarksPage(_app)));
                Tool("DocumentTools_PageLabels", "numbers", () => _app.Show(new PageLabelsPage(_app)));
                Tool("DocumentTools_InitialView", "document", () => _app.Show(new InitialViewPage(_app)));
                if (_reading.File.CanArrange) Tool("DocumentTools_InsertToc", "outline", () => ContentsPage.Show(_app));
            }
            Tool("DocumentTools_Preflight", "tick", () => ToolCards.Preflight(_app));
            Tool("DocumentTools_Accessibility", "eye", () => _app.Show(new AccessibilityPage(_app)));
            Tool("DocumentTools_Layers", "layers", () => ReportPage.Show(_app, k.W["DocumentTools_Layers"],
                (document, words) => Services.LocalizedReports.Layers(KillerPdf.Engine.Documents.PdfOptionalContentReader.Read(document), words)));
            Tool("DocumentTools_PrintProduction", "print", () => ReportPage.Show(_app, k.W["DocumentTools_PrintProduction"],
                (document, words) => Services.LocalizedReports.PrintProduction(KillerPdf.Engine.Documents.PdfPrintProductionReport.Inspect(document), words)));
            Tool("DocumentTools_Separations", "theme", () => ReportPage.Show(_app, k.W["DocumentTools_Separations"],
                (document, words) => Services.LocalizedReports.SeparationPreview(KillerPdf.Engine.Documents.PdfSeparationPreview.Create(document,
                    KillerPdf.Engine.Documents.PdfPrintProductionReport.Inspect(document).Colorants.Select(c => c.Name)), words)));
            Tool("DocumentTools_Portfolio", "attach", () => Portfolio.Card(_app));
            Tool("DocumentTools_Signatures", "fingerprint", () => ReportPage.Show(_app, k.W["DocumentTools_Signatures"],
                (document, words) => Services.LocalizedReports.Signatures(CertificatesPage.Catalog(_app).Inspect(document), words)));
            Tool("CertCatalog_Title", "lock", () => _app.Show(new CertificatesPage(_app)));
            Tool("DocumentTools_Measurements", "measure", () => _app.Show(new MeasurementsPage(_app)));
            Tool("DocumentTools_ProductionLayouts", "pages", () => ProductionPage.Card(_app));
            if (Marks.CanEdit(_reading.File.Document))
                Tool("DocumentTools_DataMerge", "table", () => _ = DataMergePage.Start(_app));
            Tool("CM_Title", "theme", () => _app.Show(new ColorManagementPage(_app)));
            Tool("DocumentTools_Macros", "settings", () => _app.Show(new MacroListPage(_app)));
            Tool("Guided_Title", "tick", () => GuidedPage.Open(_app));
            Tool("DocumentTools_FormData", "textbox", () => ToolCards.FormData(_app));
            Tool("DocumentTools_BookmarkData", "outline", () => ToolCards.BookmarkData(_app));
            if (_app.Host.Camera != null) list.Children.Add(k.Row(k.W["Scan_Start"],() => { _view.ShowPanel(false); _app.Scan(); }, "camera"));
            list.Children.Add(k.Row(k.W["Theme"], () => Dialogs.Theme(_app), "theme"));
            list.Children.Add(k.Row(k.W["DocInvertSetting"], () => Viewing.Choose(_app), "invert"));
            list.Children.Add(k.Row(k.W["Language"], () => Dialogs.Language(_app), "language"));
            list.Children.Add(k.Row(k.W.Name("TT_CloseFile"), _app.CloseDocument, "x"));
            return List(list);
        }
    }
}
