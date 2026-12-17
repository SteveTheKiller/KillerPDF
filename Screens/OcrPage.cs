using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using KillerPdf.Engine.Documents;

namespace KillerPDF.Screens
{
    /// <summary>Reads the words on scanned pages, as the Windows app's OCR menu does: the whole document made
    /// searchable, or one page's words copied. Below are the languages, as in that menu: tapping one that is not
    /// on the phone yet downloads it. Back stops a reading and changes nothing.</summary>
    internal sealed class OcrPage : Page
    {
        // About 300 dpi on A4, as on Windows (Features/Ocr/OcrController.cs).
        internal const int Largest = 2600;

        private readonly StackPanel _body = new();
        private readonly TextBlock _doing;
        private CancellationTokenSource? _stop;
        private string? _fetching;
        private string _progress = "";

        internal OcrPage(AppView app) : base(app)
        {
            _doing = K.Text("", 14, "MutedTextBrush");
            _doing.Margin = new(0, 10, 0, 0);
            Child = Titled(W["Lbl_Ocr"], _body);
            Build();
        }

        /// <summary>Done when the reading asked for last is finished, stopped or failed.</summary>
        internal Task Reading { get; private set; } = Task.CompletedTask;

        /// <summary>Done when the language download asked for last is in place, or failed.</summary>
        internal Task Downloading { get; private set; } = Task.CompletedTask;

        // Set before the first redraw, which comes before the tasks above are handed back.
        private bool _reading;
        private bool Busy => _reading || _fetching != null;

        private void Build()
        {
            _body.Children.Clear();
            bool busy = Busy;
            var copy = K.Row(W["Ctx_OcrPage"], () => Start(Copy), "copy");
            var searchable = K.Row(W.Short("Ocr_SearchablePdf"), () => Start(Searchable), "search");
            copy.IsEnabled = searchable.IsEnabled = !busy;
            _body.Children.Add(copy);
            _body.Children.Add(searchable);
            _doing.IsVisible = _reading;
            _body.Children.Add(_doing);

            _body.Children.Add(Heading(W["Ocr_Language"]));
            var chosen = OcrLanguages.Chosen(W);
            foreach (string code in OcrLanguages.Codes)
            {
                bool has = OcrLanguages.Has(App.Host, code);
                string name = OcrLanguages.NameOf(code);
                Control? flag = OcrLanguages.Speaker(code) is { } speaker ? new Flag(K, speaker, 28) : null;
                string? hint = code == _fetching ? _progress : null;
                var row = K.Row(name, () => Toggle(code), isChosen: has && chosen.Contains(code), hint: hint, after: flag);
                row.IsEnabled = !busy;
                _body.Children.Add(row);
            }
            var best = K.Switch(OcrLanguages.Best, W["Ocr_HighQuality"], on => Downloading = Better(on));
            best.IsEnabled = !busy;
            _body.Children.Add(Line(W["Ocr_HighQuality"], null, best));
        }

        // A language on the phone is chosen or left out, though one always stays. One that is not there is
        // downloaded and then chosen.
        private void Toggle(string code)
        {
            if (Busy) return;
            var chosen = OcrLanguages.Chosen(W).Where(c => OcrLanguages.Has(App.Host, c)).ToList();
            if (!OcrLanguages.Has(App.Host, code))
            {
                Downloading = Fetched([code], then: () => OcrLanguages.Choose([.. chosen, code]));
                return;
            }
            if (chosen.Contains(code)) { if (chosen.Count > 1) chosen.Remove(code); }
            else chosen.Add(code);
            OcrLanguages.Choose(chosen);
            Build();
        }

        // The larger models replace the quick ones of the languages that are chosen. Turned off, those that are
        // kept stay until a language is downloaded again.
        private async Task Better(bool on)
        {
            OcrLanguages.Best = on;
            if (!on) { Build(); return; }
            var kept = OcrLanguages.KeptBest();
            await Fetched([.. OcrLanguages.Chosen(W).Where(c => !kept.Contains(c))]);
        }

        // Downloads each language in turn into the app's folder. The first that fails says so and stops the rest.
        private async Task<bool> Fetched(IReadOnlyList<string> codes, Action? then = null)
        {
            bool best = OcrLanguages.Best;
            _stop = new CancellationTokenSource();
            try
            {
                Directory.CreateDirectory(OcrLanguages.Folder(App.Host));
                foreach (string code in codes)
                {
                    string name = OcrLanguages.NameOf(code);
                    (_fetching, _progress) = (code, W.Of("Busy_Downloading", name));
                    Build();
                    try
                    {
                        await App.Download(OcrLanguages.Address(code, best), OcrLanguages.File(App.Host, code), (came, whole) =>
                            Avalonia.Threading.Dispatcher.UIThread.Post(() => Shown(name, came, whole)), _stop.Token);
                    }
                    catch (OperationCanceledException) when (_stop.IsCancellationRequested) { return false; }
                    // No connection, or a server that fails, is no fault of the app, so it is only said.
                    catch (Exception ex) when (ex is not OutOfMemoryException)
                    {
                        App.Toast(W.Of("Err_LangDataFailed", name) + " " + ex.Message);
                        return false;
                    }
                    OcrLanguages.MarkBest(code, best);
                }
                then?.Invoke();
                return true;
            }
            finally
            {
                _fetching = null;
                _stop = null;
                Build();
            }
        }

        private void Shown(string name, long came, long? whole)
        {
            if (_fetching == null) return;
            _progress = W.Of("Busy_Downloading", name) + (whole is > 0 ? " " + ((double)came / whole.Value).ToString("P0", CultureInfo.CurrentCulture) : "");
            Build();
        }

        private void Start(Func<CancellationToken, Task> work)
        {
            if (Busy || App.Reading == null) return;
            Reading = Run(work);
        }

        private async Task Run(Func<CancellationToken, Task> work)
        {
            // The languages that are not on the phone are asked for first, as on Windows.
            var chosen = OcrLanguages.Chosen(W);
            var missing = chosen.Where(c => !OcrLanguages.Has(App.Host, c)).ToList();
            if (missing.Count > 0)
            {
                string names = string.Join(", ", missing.Select(OcrLanguages.NameOf));
                if (!await Dialogs.Ask(App, W["Lbl_Ocr"], W.Of("Dlg_LangDownloadAsk", names), "tick", W["Btn_OK"])) return;
                var downloading = Fetched(missing);
                Downloading = downloading;
                if (!await downloading) return;
            }
            _stop = new CancellationTokenSource();
            _reading = true;
            Build();
            try { await work(_stop.Token); }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                App.Host.Log(ex);
                App.Toast(W["Err_OcrFailed"] + " " + ex.Message);
            }
            finally
            {
                _stop = null;
                _reading = false;
                Build();
            }
        }

        private string Languages => string.Join("+", OcrLanguages.Chosen(W).Where(c => OcrLanguages.Has(App.Host, c)));

        // Each page drawn as large as Windows reads it, then read away from the screen's thread.
        private async Task<(int Width, int Height, PdfOcrResult Result)> ReadPage(PdfFile file, IPageReader reader, int page, CancellationToken stop)
        {
            var size = file.Pages[page];
            int width = (int)Math.Round(size.Width >= size.Height ? Largest : Largest * size.Width / size.Height);
            var picture = await Task.Run(() => file.Render(page, width, stop), stop);
            var result = await Task.Run(() => reader.Read(picture.Pixels, picture.Width, picture.Height, stop), stop);
            return (picture.Width, picture.Height, result);
        }

        private async Task Copy(CancellationToken stop)
        {
            if (App.Reading is not { } reading || App.Host.Reader is not { } make) return;
            var file = reading.File;
            int page = reading.Page;
            _doing.Text = W["Busy_Ocr"];
            PdfOcrResult result;
            using (var reader = make(OcrLanguages.Folder(App.Host), Languages))
                result = (await ReadPage(file, reader, page, stop)).Result;
            string text = result.Text.Trim();
            if (text.Length == 0) { App.Toast(W.Of("St_OcrNoTextPage", page + 1)); return; }
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard) await clipboard.SetTextAsync(text);
            App.Toast(W.Of("St_OcrCopiedPage", text.Length, page + 1, result.MeanConfidence.ToString("P0", CultureInfo.CurrentCulture)));
        }

        // Every page is read before anything is written, so a reading that is stopped leaves the document as it was.
        private async Task Searchable(CancellationToken stop)
        {
            if (App.Viewer is not { } viewer || App.Reading is not { } reading || App.Host.Reader is not { } make) return;
            var file = reading.File;
            var pages = new List<PdfOcrPixelPage>(file.Pages.Count);
            using (var reader = make(OcrLanguages.Folder(App.Host), Languages))
                for (int page = 0; page < file.Pages.Count; page++)
                {
                    _doing.Text = W["Busy_Searchable"] + "\n" + W.Of("PageOf", page + 1, file.Pages.Count);
                    var (width, height, result) = await ReadPage(file, reader, page, stop);
                    pages.Add(new PdfOcrPixelPage(width, height, result.Words));
                }
            stop.ThrowIfCancellationRequested();
            var fonts = App.Host.FontFiles;
            var written = await Task.Run(() => PdfOcrSearchableTextWriter.Write(file.Document, pages, text => Marks.FontFor(fonts, text)), stop);
            await viewer.Change(_ => written.Document);
            App.Close(this);
            if (await App.Save()) App.Toast(W.Of("St_SearchableSaved", pages.Count, written.WrittenWords));
        }

        /// <summary>Back stops what is going on, which then changes nothing.</summary>
        internal override void Leave()
        {
            _stop?.Cancel();
            App.Close(this);
        }
    }
}
