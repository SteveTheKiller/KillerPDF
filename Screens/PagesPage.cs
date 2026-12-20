using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;

namespace KillerPDF.Screens
{
    /// <summary>The document's pages small, to choose some and turn, move, copy or take them out, to add
    /// pages, and to write some or all of them to other PDFs. Every change can be undone, here and in the
    /// document.</summary>
    internal sealed class PagesPage : Page
    {
        private const int ThumbWidth = 88;
        private readonly WrapPanel _grid = new() { ItemSpacing = 6, LineSpacing = 10, HorizontalAlignment = HorizontalAlignment.Center };
        private readonly List<PageSlot> _thumbs = [];
        private readonly Drawing _drawing;
        private readonly WrapPanel _bar = new() { HorizontalAlignment = HorizontalAlignment.Center, ItemWidth = 60 };
        private readonly Border _foot;
        private readonly StackPanel _steps = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        private readonly ScrollViewer _scroller;
        private List<int> _chosen = [];

        internal PagesPage(AppView app) : base(app)
        {
            _drawing = new Drawing(() => File, app.Host.Log);
            var titled = (DockPanel)Titled(W["Phone_ArrangePages"], _grid, _steps);
            _scroller = titled.Children.OfType<ScrollViewer>().Last();
            _scroller.ScrollChanged += (_, _) => DrawThumbs();
            var foot = new Surface
            {
                Child = _bar,
                Background = K.Ground("BackgroundBrush"),
                BorderBrush = K.P.Flat("MenuBorderBrush"),
                BorderThickness = new(0, 1, 0, 0),
                Padding = new(4, 4),
            };
            foot.Cover(K.P);
            _foot = foot;
            Grid.SetRow(_foot, 1);
            Child = new Grid { RowDefinitions = new("*,Auto"), Children = { titled, _foot } };
            Build();
        }

        private PdfFile File => App.Reading!.File;

        /// <summary>The pages chosen, from the first.</summary>
        internal IReadOnlyList<int> Chosen => _chosen;

        /// <summary>The buttons along the bottom.</summary>
        internal Control Actions => _foot;

        /// <summary>Done when the change asked for last is in the file and shown.</summary>
        internal Task Working { get; private set; } = Task.CompletedTask;

        /// <summary>Done when every small page in sight is drawn.</summary>
        internal Task Drawn => _drawing.Done;

        internal override void Leave()
        {
            _drawing.Stop();
            base.Leave();
        }

        // ---- What is shown ----

        private void Build()
        {
            if (App.Reading == null) return;
            var file = File;
            _chosen = [.. _chosen.Where(i => i < file.Pages.Count).Distinct().Order()];
            double offset = _scroller.Offset.Y;
            _drawing.Stop();
            _thumbs.Clear();
            _grid.Children.Clear();
            double widest = file.Pages.Max(p => p.Width);
            for (int i = 0; i < file.Pages.Count; i++) _grid.Children.Add(Thumb(file, i, widest));
            ShowSteps();
            ShowBar();
            _scroller.Offset = new(0, offset);
            Dispatcher.UIThread.Post(DrawThumbs, DispatcherPriority.Loaded);
        }

        private Control Thumb(PdfFile file, int page, double widest)
        {
            bool chosen = _chosen.Contains(page);
            var thumb = new PageSlot(page) { Width = Math.Round(ThumbWidth * file.Pages[page].Width / widest) };
            thumb.Height = Math.Min(ThumbWidth * 1.6, file.HeightAt(page, (int)thumb.Width));
            _thumbs.Add(thumb);
            var frame = new Border
            {
                Child = thumb,
                BorderThickness = new(3),
                BorderBrush = chosen ? K.P["PrimaryBrush"] : Brushes.Transparent,
                Padding = new(2),
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            var number = K.Text((page + 1).ToString(CultureInfo.CurrentCulture), 13, chosen ? "SelectionFg" : "MutedTextBrush", TextWrapping.NoWrap);
            var pill = new Border
            {
                Child = number,
                Background = chosen ? K.P["SelectionBg"] : Brushes.Transparent,
                CornerRadius = new(9),
                Padding = new(8, 1),
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            var button = K.Button(new StackPanel { Spacing = 4, Children = { frame, pill } }, W.Of("PageOf", page + 1, file.Pages.Count), () => Toggle(page), 0);
            button.Padding = new(2);
            if (chosen) AutomationProperties.SetItemStatus(button, W["Phone_Chosen"]);
            return button;
        }

        private void DrawThumbs()
        {
            if (!IsVisible || _thumbs.Count == 0) return;
            double scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1, screen = Math.Max(1, _scroller.Bounds.Height);
            var wanted = new List<(PageSlot, int)>();
            foreach (var thumb in _thumbs)
            {
                if (thumb.IsNear(_scroller, screen / 2))
                {
                    int width = (int)Math.Round(thumb.Width * scaling);
                    if (thumb.DrawnWidth != width) wanted.Add((thumb, width));
                }
                else if (thumb.IsDrawn && !thumb.IsNear(_scroller, 3 * screen)) thumb.Drop();
            }
            _drawing.Draw(wanted);
        }

        private void ShowSteps()
        {
            var reading = App.Reading!;
            var undo = K.IconButton("undo", W["Lbl_Undo"], () => Step(undo: true), 19);
            var redo = K.IconButton("redo", W["Ctx_Redo"], () => Step(undo: false), 19);
            (undo.IsEnabled, redo.IsEnabled) = (reading.CanUndo, reading.CanRedo);
            _steps.Children.Clear();
            _steps.Children.AddRange([undo, redo]);
        }

        private void ShowBar()
        {
            int count = File.Pages.Count;
            bool any = _chosen.Count > 0;
            _bar.Children.Clear();
            void Add(string icon, string key, Action action, bool on = true)
            {
                var button = K.IconButton(icon, W[key], action, 21, 52);
                button.IsEnabled = on;
                if (!on) button.Opacity = 0.4;
                _bar.Children.Add(button);
            }
            Add("all", "Ctx_SelectAll", ChooseAll);
            Add("turnleft", "Ctx_RotateCCWShort", () => Turn(clockwise: false), any);
            Add("turnright", "Ctx_RotateCWShort", () => Turn(clockwise: true), any);
            Add("up", "Ctx_BmMoveUp", () => Move(-1), any && _chosen[0] > 0);
            Add("down", "Ctx_BmMoveDown", () => Move(1), any && _chosen[^1] < count - 1);
            Add("copy", "Ctx_Duplicate", Duplicate, any);
            Add("blank", "Ctx_AddBlankPage", Blank);
            Add("putin", "Ctx_InsertPages", Insert);
            Add("takeout", "Lbl_Extract", () => App.Show(new ExtractPage(App, _chosen)));
            // A document keeps at least one page.
            Add("trash", "Ctx_BmDelete", Delete, any && _chosen.Count < count);
        }

        // ---- Choosing ----

        private void Toggle(int page)
        {
            if (!_chosen.Remove(page)) _chosen = [.. _chosen.Append(page).Order()];
            Build();
        }

        private void ChooseAll()
        {
            int count = File.Pages.Count;
            _chosen = _chosen.Count == count ? [] : [.. Enumerable.Range(0, count)];
            Build();
        }

        // ---- Changes ----

        private void Turn(bool clockwise)
        {
            int[] pages = [.. _chosen];
            Changing(f =>
            {
                var editor = new PdfIncrementalPageEditor(f.Document);
                foreach (int page in pages) editor = clockwise ? editor.RotateClockwise(page) : editor.RotateCounterClockwise(page);
                return editor.Build();
            }, pages);
        }

        private void Move(int by)
        {
            int[] pages = [.. _chosen];
            Changing(f =>
            {
                var editor = new PdfIncrementalPageEditor(f.Document);
                // The one nearest the way they go moves first, so none jumps over another.
                foreach (int page in by < 0 ? pages : pages.Reverse()) editor = editor.MovePage(page, page + by);
                return editor.Build();
            }, [.. pages.Select(p => p + by)]);
        }

        private void Duplicate()
        {
            int[] pages = [.. _chosen];
            Changing(f =>
            {
                var source = f.Copy();
                var editor = new PdfIncrementalPageEditor(f.Document);
                // From the last, so the pages before it stay where they are.
                foreach (int page in pages.Reverse()) editor = editor.InsertImportedPage(page + 1, source, page);
                return editor.Build();
            }, [.. pages.Select((p, k) => p + k)]);
        }

        // After the last page chosen, or at the end, the size of the page before it.
        private void Blank()
        {
            int at = _chosen.Count > 0 ? _chosen[^1] + 1 : File.Pages.Count;
            Changing(f =>
            {
                var before = f.Info[at - 1];
                (double width, double height) = before.Rotation is 90 or 270 ? (before.Height, before.Width) : (before.Width, before.Height);
                return new PdfIncrementalPageEditor(f.Document).InsertBlankPage(at, width, height).Build();
            }, [at]);
        }

        private void Delete()
        {
            int[] pages = [.. _chosen];
            Changing(f =>
            {
                var editor = new PdfIncrementalPageEditor(f.Document);
                foreach (int page in pages.Reverse()) editor = editor.RemovePage(page);
                return editor.Build();
            }, []);
        }

        private void Insert() => Working = Inserted(Working);

        // Every page of another PDF goes in after the last page chosen, or at the end.
        private async Task Inserted(Task before)
        {
            await before;
            Picked? picked = null;
            try
            {
                picked = await App.PickDocument();
                if (picked == null) return;
                byte[] bytes;
                await using (var from = await picked.Read())
                {
                    using var copy = new MemoryStream();
                    await from.CopyToAsync(copy);
                    bytes = copy.ToArray();
                }
                PdfFile? source = null;
                string? password = null;
                while (source == null)
                {
                    try { source = await Task.Run(() => PdfFile.Open(bytes, picked.Name, password)); }
                    catch (PasswordNeeded needed)
                    {
                        password = await Dialogs.Password(App, picked.Name, needed.Wrong);
                        if (password == null) return;
                    }
                }
                int at = _chosen.Count > 0 ? _chosen[^1] + 1 : File.Pages.Count, count = source.Pages.Count;
                if (await Changed(f => new PdfIncrementalPageEditor(f.Document).InsertImportedDocument(at, source.Document).Build(), [.. Enumerable.Range(at, count)]))
                    App.Toast(W.Of("InsertPages_Done", count, picked.Name));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                App.Toast(W.Of("Phone_OpenFailed", picked?.Name ?? ""));
            }
        }

        private void Changing(Func<PdfFile, byte[]?> change, IReadOnlyList<int> chosen) =>
            Working = Chained(Working, () => Changed(change, chosen));

        private static async Task Chained(Task before, Func<Task> next)
        {
            await before;
            await next();
        }

        // Makes the change in the document, through the document's view, so it is undone there too. True
        // when the file changed.
        private async Task<bool> Changed(Func<PdfFile, byte[]?> change, IReadOnlyList<int> chosen)
        {
            if (App.Viewer is not { } viewer || App.Reading is not { } reading) return false;
            var was = reading.File;
            await viewer.Change(change);
            bool changed = !ReferenceEquals(reading.File, was);
            if (changed) _chosen = [.. chosen];
            Build();
            return changed;
        }

        private void Step(bool undo) => Working = Chained(Working, () =>
        {
            if (App.Viewer is { } viewer)
            {
                if (undo) viewer.Undo(); else viewer.Redo();
            }
            Build();
            return Task.CompletedTask;
        });
    }

    /// <summary>Writes some or all pages to other PDFs: the pages chosen as one PDF, every page as its own,
    /// or a PDF for every few pages. Files are named as the command line's split names them.</summary>
    internal sealed class ExtractPage : Page
    {
        private enum Way { One, EveryPage, EveryN }

        private readonly IReadOnlyList<int> _pages;
        private readonly string _document;
        private readonly StackPanel _ways = new();
        private readonly StackPanel _every = new(), _naming = new();
        private readonly TextBox _everyBox, _nameBox;
        private readonly TextBlock _summary, _wrong;
        private Way _way = Way.One;

        internal ExtractPage(AppView app, IReadOnlyList<int> chosen) : base(app)
        {
            var file = app.Reading!.File;
            _pages = chosen.Count > 0 ? [.. chosen] : [.. Enumerable.Range(0, file.Pages.Count)];
            _document = SplitNames.Base(Path.GetFileNameWithoutExtension(file.Name)) ?? "document";
            _everyBox = K.Box(W["InsertPages_Pages"]);
            _everyBox.Text = "2";
            _everyBox.TextChanged += (_, _) => ShowWays();
            _nameBox = K.Box(W["Split_BaseName"]);
            _nameBox.Text = _document;
            _nameBox.TextChanged += (_, _) => ShowWays();
            _every.Children.AddRange([Label("InsertPages_Pages"), K.Field(_everyBox)]);
            _naming.Children.AddRange([Label("Split_BaseName"), K.Field(_nameBox)]);
            _summary = K.Text("", 14, "MutedTextBrush");
            _summary.Margin = new(0, 14, 0, 0);
            _wrong = Wrong();
            var write = K.Act("tick", W["Lbl_Extract"], () => Writing = Write());
            Child = Titled(W["Lbl_Extract"], new StackPanel { Children = { _ways, _every, _naming, _summary, _wrong } }, write);
            ShowWays();
        }

        /// <summary>Done when the files asked for last are written, or it turned out they could not be.</summary>
        internal Task Writing { get; private set; } = Task.CompletedTask;

        private int? Every => int.TryParse(_everyBox.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n > 0 ? n : null;

        private void ShowWays()
        {
            int first = _pages[0] + 1, last = _pages[^1] + 1;
            bool together = last - first + 1 == _pages.Count;
            string one = together ? W.Of("Split_Range", first, last) : W.Of("Split_List", SplitNames.List(_pages));
            _ways.Children.Clear();
            _ways.Children.Add(K.Row(one, () => Choose(Way.One), "document", _way == Way.One));
            _ways.Children.Add(K.Row(W["Split_EveryPage"], () => Choose(Way.EveryPage), "pages", _way == Way.EveryPage));
            _ways.Children.Add(K.Row(W.Of("Split_EveryN", Every ?? 2), () => Choose(Way.EveryN), "copy", _way == Way.EveryN));
            _every.IsVisible = _way == Way.EveryN;
            _naming.IsVisible = _way != Way.One;
            _wrong.IsVisible = false;
            _summary.Text = Plan() is { } parts
                ? parts.Count == 1 ? W.Of("Split_OneFileSummary", parts[0].Name) : W.Of("Split_FilesSummary", parts.Count, parts[0].Name, parts[^1].Name)
                : "";
        }

        private void Choose(Way way)
        {
            _way = way;
            ShowWays();
        }

        // The files a split writes, or null when what was typed cannot make them.
        private IReadOnlyList<SplitNames.Part>? Plan()
        {
            if (_way == Way.One || SplitNames.Base(_nameBox.Text ?? "") is not { } name) return null;
            int count = App.Reading!.File.Pages.Count;
            if (_way == Way.EveryPage) return SplitNames.EveryPage(count, name);
            return Every is { } every ? SplitNames.EveryN(count, every, name) : null;
        }

        private async Task Write()
        {
            if (App.Reading is not { } reading) return;
            var file = reading.File;
            try
            {
                if (_way == Way.One)
                {
                    var bytes = await Task.Run(() => PdfDocumentSplitter.Extract(file.Copy(), _pages));
                    string suggested = $"{_document} ({SplitNames.List(_pages)}).pdf";
                    if (await App.PickSaveTarget(suggested) is not { } target) return;
                    if (target.Write is not { } write) throw new IOException(target.Name);
                    await AppView.WriteTo(write, bytes);
                    App.Toast(W.Counted("Extracted", _pages.Count, _pages.Count, target.Name));
                }
                else
                {
                    if (SplitNames.Base(_nameBox.Text ?? "") == null) { _wrong.Say(W["Split_BadName"]); return; }
                    if (Plan() is not { } parts) { _wrong.Say(W["Split_BadEvery"]); return; }
                    if (await App.PickFolder() is not { } folder) return;
                    var source = await Task.Run(file.Copy);
                    foreach (var part in parts)
                    {
                        var bytes = await Task.Run(() => PdfDocumentSplitter.Extract(source, part.Pages));
                        await using var stream = await folder.Create(part.Name);
                        await stream.WriteAsync(bytes);
                        await stream.FlushAsync();
                    }
                    App.Toast(W.Of("Split_Wrote", parts.Count, folder.Name));
                }
                App.Close(this);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                App.Host.Log(ex);
                App.Toast(W["Err_SplitFailed"] + " " + ex.Message);
            }
        }
    }

    /// <summary>The names the command line's split gives its files, so a script and the phone agree: one
    /// per page is "name-page-001.pdf", never fewer than three digits, and every few pages is "name-1.pdf",
    /// as wide as the count of files.</summary>
    internal static class SplitNames
    {
        internal sealed record Part(string Name, IReadOnlyList<int> Pages);

        /// <summary>A typed name tidied as the engine tidies it, or null when it cannot name a file on any
        /// system the app runs on.</summary>
        internal static string? Base(string typed)
        {
            if (string.IsNullOrWhiteSpace(typed) || typed.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|', '\0']) >= 0) return null;
            string tidy = string.Join(' ', typed.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim(' ', '.');
            return tidy.Length == 0 ? null : tidy;
        }

        internal static IReadOnlyList<Part> EveryPage(int count, string name)
        {
            int digits = Math.Max(3, count.ToString(CultureInfo.InvariantCulture).Length);
            return [.. Enumerable.Range(0, count).Select(p => new Part($"{name}-page-{(p + 1).ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0')}.pdf", [p]))];
        }

        internal static IReadOnlyList<Part> EveryN(int count, int every, string name)
        {
            int parts = (count + every - 1) / every, width = parts.ToString(CultureInfo.InvariantCulture).Length;
            return [.. Enumerable.Range(0, parts).Select(k => new Part(
                $"{name}-{(k + 1).ToString(CultureInfo.InvariantCulture).PadLeft(width, '0')}.pdf",
                [.. Enumerable.Range(k * every, Math.Min(every, count - k * every))]))];
        }

        /// <summary>Page numbers as people write them: "1-3, 5".</summary>
        internal static string List(IReadOnlyList<int> pages)
        {
            var runs = new List<string>();
            for (int i = 0; i < pages.Count;)
            {
                int j = i;
                while (j + 1 < pages.Count && pages[j + 1] == pages[j] + 1) j++;
                runs.Add(j == i ? (pages[i] + 1).ToString(CultureInfo.InvariantCulture) : $"{pages[i] + 1}-{pages[j] + 1}");
                i = j + 1;
            }
            return string.Join(", ", runs);
        }
    }
}
