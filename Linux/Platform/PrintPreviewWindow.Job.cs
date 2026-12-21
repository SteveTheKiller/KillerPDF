// The print window is Controls/PrintPreviewWindow.cs. Here its sheets become a PDF and go to CUPS. Windows takes the sheets as
// live controls; here each one is laid out by the same code and its pictures are read off with their places. Only a few
// sheets' pixels are in memory at once, though every packed sheet stays there until the PDF is written.
using System.Printing;
using KillerPdf.Engine.Authoring;
using KillerPDF.Services;

namespace KillerPDF
{
    internal sealed partial class PrintPreviewWindow
    {
        private sealed record Placed(BitmapSource Picture, double X, double Y, double Width, double Height);

        /// <summary>The "..." button: the printer's own options from CUPS, such as stapling, paper type and quality, where Windows
        /// opens the driver's dialog. What is chosen rides on every job to this printer until another printer is picked.</summary>
        private void ShowPrinterProperties()
        {
            if (_queue is null)
            {
                KillerDialog.Show(this, S("Str_Dlg_NoPrinter"), "KillerPDF", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (_printing) return;
            var options = _queue.GetPrintCapabilities().Options;
            var chosen = _driverTicket?.PrinterOptions ?? [];
            var dialog = new PrinterOptionsDialog(this, _queue.FullName, options, chosen, ApplyComboStyle);
            dialog.ShowDialog();
            if (dialog.Chosen is not { } picked) return;   // canceled: everything stays as it was
            var ticket = _driverTicket ?? new PrintTicket();
            ticket.PrinterOptions.Clear();
            foreach (var (key, value) in picked) ticket.PrinterOptions[key] = value;
            _driverTicket = ticket;
        }

        private async Task<bool> SpoolSheets(List<int> indices, int copies, double aw, double ah, PrintTicket ticket, TextBlock status, CancellationToken cancel)
        {
            // The job's pages are converted already, so nothing shows them back as a proof.
            var layout = CurrentLayout() with { ProofColor = false };
            bool gray = layout.Grayscale;
            string printer = _queue!.FullName;
            const double PointsPerDip = 72.0 / 96;
            double width = aw * PointsPerDip, height = ah * PointsPerDip;
            var pages = new BitmapSource?[_pages.Length];
            int[] w = new int[_pages.Length], h = new int[_pages.Length];
            // Packing a sheet takes far longer than drawing it, so a few are packed at once. The gate also caps how many sheets'
            // pictures are in memory.
            var packing = new List<Task<PdfContentStreamBuilder>>();
            var gate = new SemaphoreSlim(Math.Clamp(Environment.ProcessorCount / 2, 1, 4));
            int done = 0;
            PdfContentStreamBuilder[] sheets;
            try
            {
            using (var session = await Task.Run(() => PdfPageRenderSession.OpenEngineFirst(_renderPath, _printDpi / 72.0, null, forPrinting: true), cancel))
                foreach (var sheet in PrintJobTicket.Sheets(indices, layout.NUp, layout.Reverse))
                {
                    await gate.WaitAsync(cancel);
                    if (packing.Find(p => p.IsFaulted) is { } failed) await failed;
                    foreach (int idx in sheet)
                    {
                        var size = PlacementFor(idx, aw, ah, layout);
                        (pages[idx], w[idx], h[idx]) = await Task.Run(() =>
                        {
                            // Each page renders at the size it prints on the sheet.
                            var page = PrintPagePlacement.Render(session, idx, _pageDipW[idx], _pageDipH[idx], size, _printDpi, requireComplete: false, cancel);
                            layout.PrinterColor?.ConvertSrgbBgra32(page.Pixels, cancel);
                            return (Pixels.Picture(page.Pixels, page.Width, page.Height), page.Width, page.Height);
                        }, cancel);
                        status.Text = string.Format(S("Str_Print_Preparing"), ++done, indices.Count);
                    }
                    // Grayscale is left to the picture's own encoding below.
                    var composed = ComposeSheet(sheet, aw, ah, pages, w, h, layout with { Grayscale = false });
                    List<Placed> placed = [.. composed.Children.OfType<Canvas>().SelectMany(c => c.Children.OfType<Image>())
                        .Select(i => new Placed((BitmapSource)i.Source!, Canvas.GetLeft(i), Canvas.GetTop(i), i.Width, i.Height))];
                    foreach (int idx in sheet)
                    {
                        // A turned page goes on as a copy.
                        if (pages[idx] is { } page && !placed.Exists(p => ReferenceEquals(p.Picture, page))) page.Dispose();
                        pages[idx] = null;
                    }
                    packing.Add(Task.Run(() =>
                    {
                        int encoded = 0;
                        try
                        {
                            var content = new PdfContentStreamBuilder();
                            foreach (var p in placed)
                            {
                                cancel.ThrowIfCancellationRequested();
                                // A PDF counts up from the bottom of the sheet.
                                content.DrawImage(Encode(p.Picture, gray), p.X * PointsPerDip, height - (p.Y + p.Height) * PointsPerDip, p.Width * PointsPerDip, p.Height * PointsPerDip);
                                encoded++;
                            }
                            return content;
                        }
                        finally
                        {
                            // Encoding frees each picture; the ones a cancelled or failed sheet never reached are freed here.
                            for (int i = encoded; i < placed.Count; i++) placed[i].Picture.Dispose();
                            gate.Release();
                        }
                    }, CancellationToken.None));
                }
            sheets = await Task.WhenAll(packing);
            }
            catch
            {
                // The sheets already being packed finish before anything is given up, so none is left running unobserved.
                try { await Task.WhenAll(packing); }
                catch (Exception e) when (e is OperationCanceledException or InvalidOperationException or IOException or ArgumentException) { }
                throw;
            }
            finally
            {
                foreach (var page in pages) page?.Dispose();
                gate.Dispose();
            }

            status.Text = S("Str_Print_Sending");
            string file = App.MakeTempFile("printjob");
            try
            {
                await Task.Run(() =>
                {
                    // Copies repeat the sheets, which share their pictures. A two-sided copy that ends on a front gets a blank back,
                    // so the next one starts on a fresh sheet.
                    var job = new PdfDocumentBuilder();
                    bool pad = layout.Duplex && copies > 1 && sheets.Length % 2 == 1;
                    for (int copy = 0; copy < copies; copy++)
                    {
                        cancel.ThrowIfCancellationRequested();
                        foreach (var sheet in sheets) job.AddPage(width, height, sheet);
                        if (pad && copy < copies - 1) job.AddBlankPage(width, height);
                    }
                    File.WriteAllBytes(file, job.Build());
                }, cancel);
                await Cups.Print(printer, ticket, file, cancel);
            }
            finally { try { File.Delete(file); } catch (IOException) { } }
            return true;
        }

        /// <summary>Keeps everything but digits out of a number box, typed or pasted.</summary>
        private static void DigitsOnly(TextBox box)
        {
            box.AddHandler(InputElement.TextInputEvent, (_, e) => e.Handled |= !(e.Text ?? "").All(char.IsDigit), RoutingStrategies.Tunnel);
            box.PastingFromClipboard += (_, e) =>
            {
                e.Handled = true;
                if (KillerFamily.Compat.Clipboard.GetText().Trim() is { Length: > 0 } text && text.All(char.IsDigit)) box.SelectedText = text;
            };
        }

        /// <summary>A picture's colors, or its gray, packed for the job. The page is drawn on white, so it carries no transparency.</summary>
        internal static PdfImage Encode(BitmapSource picture, bool gray)
        {
            int width = picture.PixelWidth, height = picture.PixelHeight, step = gray ? 1 : 3;
            byte[] to = new byte[checked(width * height * step)];
            // A page runs past 30 MB, so it is read a few rows at a time.
            const int Band = 64;
            byte[] from = new byte[width * 4 * Math.Min(Band, height)];
            for (int top = 0, put = 0; top < height; top += Band)
            {
                int rows = Math.Min(Band, height - top);
                picture.CopyPixels(new Int32Rect(0, top, width, rows), from, width * 4, 0);
                for (int at = 0, end = width * 4 * rows; at < end; at += 4, put += step)
                {
                    if (gray) to[put] = (byte)((from[at + 2] * 77 + from[at + 1] * 150 + from[at] * 29 + 128) >> 8);
                    else (to[put], to[put + 1], to[put + 2]) = (from[at + 2], from[at + 1], from[at]);
                }
            }
            picture.Dispose();   // its pixels are not the collector's, which would let many of them pile up
            return gray ? PdfImage.FromGray(width, height, to, System.IO.Compression.CompressionLevel.Fastest) : PdfImage.FromRgb(width, height, to, System.IO.Compression.CompressionLevel.Fastest);
        }
    }
}

namespace KillerPDF.Services
{
    internal static partial class PrintJobTicket
    {
        /// <summary>Writes the print window's settings onto a ticket. The sheets carry their own orientation and copies.</summary>
        internal static PrintTicket Apply(PrintTicket ticket, Settings settings, int copies, bool fromDriverDialog, bool documentDuplex = false)
        {
            ticket.Duplexing = !settings.TwoSided ? Duplexing.OneSided : settings.ShortEdge ? Duplexing.TwoSidedShortEdge : Duplexing.TwoSidedLongEdge;
            ticket.OutputColor = settings.Grayscale ? OutputColor.Grayscale : OutputColor.Color;
            ticket.PrinterColors = settings.AppManagesColor;
            if (settings.Media is not null) ticket.PageMediaSize = settings.Media;
            if (settings.Source is { } source) ticket.InputBin = source;
            return ticket;
        }
    }
}
