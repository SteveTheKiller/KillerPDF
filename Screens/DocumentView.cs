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

namespace KillerPDF.Screens
{
    internal enum PanelMode { Pages, Recent, Outline, Tools }

    /// <summary>What is kept of an open document while the screens are made again for a new theme or
    /// language: the file, where it is read, how near, and the panel.</summary>
    internal sealed class Reading(PdfFile file, Picked source)
    {
        internal PdfFile File { get; } = file;

        /// <summary>Where the file came from, and since Save As, where it went.</summary>
        internal Picked Source { get; set; } = source;

        /// <summary>Something was changed since the file was opened or saved.</summary>
        internal bool Changed { get; set; }
        internal int Page { get; set; }
        internal double Zoom { get; set; } = 1;
        internal PanelMode Mode { get; set; } = PanelMode.Pages;
        internal bool PanelOpen { get; set; }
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
        private readonly StackPanel _pages = new() { Spacing = Gap, Margin = new(Gap), HorizontalAlignment = HorizontalAlignment.Center };
        private readonly List<PageSlot> _slots = [];
        private readonly TextBlock _where;
        private readonly Border _wherePill;
        private readonly Drawing _drawing;
        private readonly SidePanel _panel;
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
            _drawing = new Drawing(reading.File, app.Host.Log);
            RowDefinitions = new("Auto,*");

            // The line at the top.
            var panelButton = k.IconButton("panel", k.W.Name("TT_ExpandSidebar"), () => ShowPanel(true));
            var close = k.IconButton("x", k.W.Name("TT_CloseFile"), app.CloseDocument);
            DockPanel.SetDock(panelButton, Dock.Left);
            DockPanel.SetDock(close, Dock.Right);
            var name = k.Text(reading.File.Name, 17, wrap: TextWrapping.NoWrap);
            name.Margin = new(6, 0);
            AutomationProperties.SetHeadingLevel(name, 1);
            _head.Children.AddRange([panelButton, close, name]);
            var top = new Border
            {
                Child = _head,
                Background = k.Ground("BackgroundBrush"),
                BorderBrush = k.P.Flat("MenuBorderBrush"),
                BorderThickness = new(0, 0, 0, 1),
            };
            Children.Add(top);

            // The pages.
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
            _scroller.DoubleTapped += (_, _) => Zoom(_reading.Zoom > 1.01 ? 1 : 2.5);

            _where = k.Text("", 13, "MenuTextBrush", TextWrapping.NoWrap);
            AutomationProperties.SetLiveSetting(_where, AutomationLiveSetting.Polite);
            _wherePill = new Border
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

            _panel = new SidePanel(app, this, reading);
            var body = new Panel { Children = { _scroller, _wherePill, edge, _panel } };
            SetRow(body, 1);
            Children.Add(body);
            ShowPanel(reading.PanelOpen);
            Place();
        }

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
            _head.Margin = new(6 + safe.Left, safe.Top, 6 + safe.Right, 0);
            _wherePill.Margin = new(0, 0, 0, 14 + safe.Bottom);
            _pages.Margin = new(Gap + safe.Left, Gap, Gap + safe.Right, Gap + safe.Bottom + 40);
            _panel.Place(safe);
        }

        // ---- Size, zoom and drawing ----

        private double Scale => _scroller.Bounds.Width <= 0 ? 0
            : Math.Max(1, _scroller.Bounds.Width - 2 * Gap - _app.Safe.Left - _app.Safe.Right) * _reading.Zoom / File.Pages.Max(p => p.Width);

        /// <summary>Gives every page its size for the width of the screen and the zoom.</summary>
        private void Size(bool keep, bool draw = true)
        {
            double scale = Scale;
            if (scale <= 0) return;
            int page = _reading.Page;
            _sizing = true;
            for (int i = 0; i < _slots.Count; i++)
                (_slots[i].Width, _slots[i].Height) = (Math.Round(File.Pages[i].Width * scale), Math.Round(File.Pages[i].Height * scale));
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

        internal void GoTo(int page)
        {
            if (_slots.Count == 0) return;
            page = Math.Clamp(page, 0, _slots.Count - 1);
            _reading.Page = page;
            _going = true;
            _scroller.Offset = new(_scroller.Offset.X, Math.Max(0, Top(_slots[page]) - Gap));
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

        /// <summary>Back: the panel closes first.</summary>
        internal bool Back()
        {
            if (!_reading.PanelOpen) return false;
            ShowPanel(false);
            return true;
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
        private const int ThumbWidth = 120;

        internal SidePanel(AppView app, DocumentView view, Reading reading)
        {
            _app = app;
            _view = view;
            _reading = reading;
            var k = app.Kit;
            _drawing = new Drawing(reading.File, app.Host.Log);
            _veil.Tapped += (_, _) => view.ShowPanel(false);
            _title = k.Text("", 18, wrap: TextWrapping.NoWrap);
            AutomationProperties.SetHeadingLevel(_title, 2);
            var close = k.IconButton("left", k.W.Name("TT_CollapseSidebar"), () => view.ShowPanel(false), 18);
            DockPanel.SetDock(close, Dock.Right);
            _top = new Border { Child = new DockPanel { Height = 56, Margin = new(14, 0, 4, 0), Children = { close, _title } } };
            DockPanel.SetDock(_top, Dock.Top);
            _foot = new Border { Child = _modes, BorderBrush = k.P.Flat("MenuBorderBrush"), BorderThickness = new(0, 1, 0, 0) };
            DockPanel.SetDock(_foot, Dock.Bottom);
            _sheet = new Border
            {
                Child = new DockPanel { Children = { _top, _foot, _content } },
                Background = k.Ground("PaneBrush"),
                BorderBrush = k.P.Flat("MenuBorderBrush"),
                BorderThickness = new(0, 0, 1, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
            };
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
            _top.Padding = new(safe.Left, safe.Top, 0, 0);
            _foot.Padding = new(safe.Left, 0, 0, safe.Bottom);
        }

        internal void Show(bool open)
        {
            IsVisible = open;
            if (open) Choose(_reading.Mode, slide: false);
            else _drawing.Stop();
        }

        internal void Stop() => _drawing.Stop();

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
            var grid = new WrapPanel { ItemSpacing = 10, LineSpacing = 12, HorizontalAlignment = HorizontalAlignment.Center };
            var file = _reading.File;
            double widest = file.Pages.Max(p => p.Width);
            for (int i = 0; i < file.Pages.Count; i++)
            {
                int page = i;
                var thumb = new PageSlot(i) { Width = Math.Round(ThumbWidth * file.Pages[i].Width / widest) };
                thumb.Height = Math.Min(ThumbWidth * 1.6, file.HeightAt(i, (int)thumb.Width));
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
            if (_reading.File.Outline.Count == 0) return Empty(k.W["Phone_NoOutline"]);
            var list = new StackPanel();
            void Add(IReadOnlyList<PdfBookmarkInfo> items, int level)
            {
                foreach (var item in items)
                {
                    string title = string.IsNullOrWhiteSpace(item.Title) ? k.W["Outline_Untitled"] : item.Title;
                    var row = k.Row(title, () => { if (item.DestinationPageIndex is { } page) Go(page); });
                    row.Margin = new(level * 16, 0, 0, 0);
                    row.IsEnabled = item.DestinationPageIndex != null;
                    list.Children.Add(row);
                    Add(item.Children, level + 1);
                }
            }
            Add(_reading.File.Outline, 0);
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
                    k.Row(k.W.Name("TT_Save"), () => { _view.ShowPanel(false); _app.Save(); }, "save"),
                    k.Row(k.W.Name("TT_SaveAs"), () => { _view.ShowPanel(false); _app.SaveAs(); }, "saveas"),
                },
            };
            if (_app.Host.Scan is { } scan) list.Children.Add(k.Row(k.W["Scan_Start"], () => { _view.ShowPanel(false); scan(); }, "camera"));
            list.Children.Add(k.Row(k.W["Theme"], () => Dialogs.Theme(_app), "theme"));
            list.Children.Add(k.Row(k.W["Language"], () => Dialogs.Language(_app), "language"));
            list.Children.Add(k.Row(k.W.Name("TT_CloseFile"), _app.CloseDocument, "x"));
            return List(list);
        }
    }
}
