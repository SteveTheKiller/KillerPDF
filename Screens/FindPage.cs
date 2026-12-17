using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Threading;
using KillerPdf.Engine.Documents;

namespace KillerPDF.Screens
{
    /// <summary>Find Text, as Ctrl+F does on Windows: what was typed, found on every page the way the Windows
    /// app finds it, with a word set as a ligature or broken over a line still found. Each place is listed
    /// with the words around it; choosing one goes to it, and every place found stays marked on the pages
    /// until the next search or a change to the file.</summary>
    internal sealed class FindPage : Page
    {
        // More than this is more than anyone reads through on a phone.
        private const int Most = 1000;

        private readonly TextBox _box;
        private readonly StackPanel _results = new();
        private readonly TextBlock _summary;
        private CancellationTokenSource? _stop;

        internal FindPage(AppView app) : base(app)
        {
            var reading = app.Reading!;
            _box = K.Box(W.Name("TT_Search"));
            _box.Text = reading.Query;
            TextInputOptions.SetReturnKeyType(_box, TextInputReturnKeyType.Search);
            _box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Find(); } };
            var field = K.Field(_box, K.IconButton("search", W.Name("TT_Search"), Find));
            var matchCase = K.Chip(W.Name("Search_MatchCaseTT"), reading.MatchCase, () =>
            {
                reading.MatchCase = !reading.MatchCase;
                if (!string.IsNullOrWhiteSpace(_box.Text)) Find();
            });
            var chips = Chips();
            chips.Children.Add(matchCase);
            chips.Margin = new(0, 8, 0, 0);
            _summary = K.Text("", 14, "MutedTextBrush");
            _summary.Margin = new(0, 10, 0, 2);
            var head = new StackPanel { Margin = new(18, 0, 18, 4), MaxWidth = 640, Children = { field, chips, _summary } };
            Child = Titled(W.Name("TT_Search"), _results, under: head);
            if (reading.Found.Count > 0) List();
            AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(() => _box.Focus(), DispatcherPriority.Loaded);
        }

        /// <summary>Done when the search asked for last has listed what it found, or was stopped.</summary>
        internal Task Finding { get; private set; } = Task.CompletedTask;

        private void Find()
        {
            string query = (_box.Text ?? "").Trim();
            if (query.Length == 0 || App.Reading is not { } reading) return;
            _stop?.Cancel();
            _stop = new CancellationTokenSource();
            Finding = Run(reading, query, _stop.Token);
        }

        private async Task Run(Reading reading, string query, CancellationToken stop)
        {
            _summary.Text = W["Phone_Working"];
            _results.Children.Clear();
            var file = reading.File;
            bool matchCase = reading.MatchCase;
            IReadOnlyList<Hit> hits;
            try { hits = await Task.Run(() => Search(file, query, matchCase, stop), stop); }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                App.Host.Log(ex);
                _summary.Text = W["Search_Error"] + " " + ex.Message;
                return;
            }
            if (stop.IsCancellationRequested || !ReferenceEquals(file, reading.File)) return;
            (reading.Query, reading.Found, reading.FoundAt) = (query, hits, -1);
            List();
            App.Viewer?.ShowFound();
        }

        // The Windows app's finder, from the engine. A page that can't be read is passed over.
        internal static IReadOnlyList<Hit> Search(PdfFile file, string query, bool matchCase, CancellationToken stop)
        {
            var reader = new PdfPageContentReader(file.Document);
            var pages = new List<PdfPageContent?>(file.Pages.Count);
            for (int i = 0; i < file.Pages.Count; i++)
            {
                stop.ThrowIfCancellationRequested();
                try { pages.Add(reader.Read(i)); }
                catch (Exception ex) when (ex is not OutOfMemoryException and not OperationCanceledException) { pages.Add(null); }
            }
            var options = new PdfRedactionSearchOptions { Kind = PdfRedactionSearchKind.ExactText, Query = query, MatchCase = matchCase, Timeout = TimeSpan.FromSeconds(2) };
            return [.. PdfRedactionSearch.Find(pages, options, stop).Matches.Take(Most + 1).Select(m => new Hit(m.PageIndex, Around(pages[m.PageIndex]!, m),
                [.. (m.Areas.Count > 0 ? m.Areas : [m.Bounds]).Select(b => Marks.ContentToShown(file.Info[m.PageIndex], b))]))];
        }

        // The words found, with a few on either side.
        private static string Around(PdfPageContent page, PdfRedactionMatch match)
        {
            int from = Math.Max(0, match.FirstWordIndex - 5), to = Math.Min(page.Words.Count, match.FirstWordIndex + match.WordCount + 5);
            string words = string.Join(' ', page.Words.Skip(from).Take(to - from).Select(w => w.Text));
            // Isolated, so the document's own writing direction holds whatever language the app is in.
            return "⁨" + (from > 0 ? "… " : "") + words + (to < page.Words.Count ? " …" : "") + "⁩";
        }

        private void List()
        {
            if (App.Reading is not { } reading) return;
            var hits = reading.Found;
            _summary.Text = hits.Count == 0 ? W["Search_NoMatches"]
                : hits.Count > Most ? W["Search_TooManyTT"]
                : W.Of("Search_Summary", hits.Count, hits.Select(h => h.Page).Distinct().Count());
            _results.Children.Clear();
            int pages = reading.File.Pages.Count;
            for (int i = 0; i < Math.Min(hits.Count, Most); i++)
            {
                int which = i;
                var row = K.Row(hits[i].Words, () => Go(which), isChosen: i == reading.FoundAt, hint: W.Of("PageOf", hits[i].Page + 1, pages));
                _results.Children.Add(row);
            }
        }

        private void Go(int which)
        {
            if (App.Reading is not { } reading) return;
            reading.FoundAt = which;
            App.Close(this);
            App.Viewer?.ShowFound();
        }

        internal override void Leave()
        {
            _stop?.Cancel();
            App.Close(this);
        }
    }

    /// <summary>Go to page: a page number, typed. The page being read is where it starts.</summary>
    internal sealed class GoToPage : Page
    {
        private readonly TextBox _box;

        internal GoToPage(AppView app) : base(app)
        {
            var reading = app.Reading!;
            int count = reading.File.Pages.Count;
            _box = K.Box(W.Of("PageOf", reading.Page + 1, count));
            TextInputOptions.SetContentType(_box, TextInputContentType.Digits);
            TextInputOptions.SetReturnKeyType(_box, TextInputReturnKeyType.Go);
            _box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Go(); } };
            var field = K.Field(_box, K.IconButton("right", W.Name("TT_GoToPage"), Go));
            var body = new StackPanel { Margin = new(0, 4, 0, 0), Spacing = 4, Children = { field } };
            body.Children.Add(K.Row(W.Of("PageOf", 1, count), () => Went(0), "up"));
            body.Children.Add(K.Row(W.Of("PageOf", count, count), () => Went(count - 1), "down"));
            Child = Titled(W.Name("TT_GoToPage"), body);
            AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(() => _box.Focus(), DispatcherPriority.Loaded);
        }

        private void Go()
        {
            if (!int.TryParse((_box.Text ?? "").Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.CurrentCulture, out int page)) return;
            Went(page - 1);
        }

        private void Went(int page)
        {
            App.Close(this);
            App.Viewer?.GoTo(page);
        }
    }
}
