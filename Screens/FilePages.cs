using System.Globalization;
using System.IO.Compression;
using Avalonia.Controls;
using KillerPdf.Engine.Documents;

namespace KillerPDF.Screens
{
    /// <summary>The desktop's Save menu tiles that make another file from the open one: the PDF in a zip, its pages
    /// as pictures and its content as an office or text document (Shell/ImportAndZip.cs and Shell/FileOperations.cs),
    /// and Import, which makes a new PDF from pictures.</summary>
    internal static class FileTiles
    {
        /// <summary>The file as it is now, in a zip beside it, as the desktop zips the saved file.</summary>
        internal static async Task Zip(AppView app)
        {
            var w = app.Kit.W;
            var file = app.Reading!.File;
            byte[] zip;
            try
            {
                zip = await Task.Run(() =>
                {
                    using var memory = new MemoryStream();
                    using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
                    {
                        var entry = archive.CreateEntry(Path.GetFileName(file.Name), CompressionLevel.Optimal);
                        using var into = entry.Open();
                        into.Write(file.Bytes);
                    }
                    return memory.ToArray();
                });
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                app.Host.Log(ex);
                app.Toast(w["Err_ZipFailed"] + " " + ex.Message);
                return;
            }
            string name = ToolCards.Stem(app) + ".zip";
            if (await ToolCards.Write(app, name, zip))
                app.Toast(string.Format(CultureInfo.CurrentCulture, w["Status_Zipped"], name, Size(zip.LongLength), Size(file.Bytes.LongLength)));
        }

        internal static string Size(long bytes) => (bytes / 1024d).ToString("N1", CultureInfo.CurrentCulture) + " KB";

        /// <summary>A new PDF, one page for each picture chosen, opened as a document that is in no file yet.</summary>
        internal static async Task Import(AppView app)
        {
            var w = app.Kit.W;
            var picked = await app.PickPictures();
            if (picked.Count == 0) return;
            var pictures = new List<Picture>();
            foreach (var one in picked)
            {
                Picture? picture = null;
                try
                {
                    await using var stream = await one.Read();
                    using var memory = new MemoryStream();
                    await stream.CopyToAsync(memory);
                    picture = app.Host.Decode(memory.ToArray());
                }
                catch (Exception ex) when (ex is not OutOfMemoryException) { app.Host.Log(ex); }
                if (picture == null) { app.Toast(w["Err_LoadImageFailed"] + " " + one.Name); return; }
                pictures.Add(picture);
            }
            byte[] bytes;
            var jpeg = app.Host.Jpeg;
            try { bytes = await Task.Run(() => ScanPictures.Document(pictures, ScanLook.Original, jpeg)); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                app.Host.Log(ex);
                app.Toast(w["Err_ImportFailed"] + " " + ex.Message);
                return;
            }
            await app.Made("Imported.pdf", bytes);
            app.Toast(string.Format(CultureInfo.CurrentCulture, w["Status_Imported"], pictures.Count));
        }
    }

    /// <summary>The pages as PNG or JPEG pictures at a chosen resolution, into one folder, named as the desktop names
    /// them.</summary>
    internal sealed class ExportImagesPage : Page
    {
        private static readonly int[] Resolutions = [72, 96, 150, 200, 300, 600];
        private readonly TextBox _range;
        private readonly TextBlock _wrong;
        private bool _jpeg;
        private int _dpi = 150;

        internal ExportImagesPage(AppView app) : base(app)
        {
            _wrong = Wrong();
            _range = K.Box("");
            Avalonia.Automation.AutomationProperties.SetName(_range, W["Stamp_Pages"]);
            var range = K.Field(_range);
            range.Margin = new(0, 4, 0, 0);
            var hint = K.Text(W["Print_PagesHint"], 14, "MutedTextBrush");
            hint.Margin = new(0, 4, 0, 0);
            var body = new StackPanel
            {
                Children =
                {
                    Pick(W["ExportImg_Format"], new[] { false, true }, () => _jpeg, j => j ? "JPEG" : "PNG", j => _jpeg = j),
                    Pick(W.Short("ExportImg_Dpi"), Resolutions, () => _dpi, d => d.ToString(App.Host.Region), d => _dpi = d),
                    Label("Stamp_Pages"), range, hint, _wrong,
                },
            };
            Child = Titled(W["ExportImg_Suffix"], body, K.Act("tick", W["ExportImg_Export"], () => _ = Export()));
        }

        internal void Choose(bool jpeg, int dpi, string range) { (_jpeg, _dpi) = (jpeg, dpi); _range.Text = range; Picked(); }

        internal Task Exporting { get; private set; } = Task.CompletedTask;

        internal Task Export() => Exporting = Run();

        private async Task Run()
        {
            var file = App.Reading!.File;
            var pages = Burning.Range(_range.Text, file.Pages.Count);
            if (pages.Count == 0) { _wrong.Say(W["InvalidRange"]); return; }
            if (_jpeg && App.Host.Jpeg == null) { _wrong.Say(W["ExportImg_Format"]); return; }
            if (await App.PickFolder() is not { } folder) return;
            string stem = ToolCards.Stem(App);
            var jpeg = App.Host.Jpeg;
            int dpi = _dpi;
            bool asJpeg = _jpeg;
            try
            {
                foreach (int page in pages)
                {
                    var picture = await Task.Run(() => file.Render(page, (int)Math.Round(file.Pages[page].Width * dpi / 72d), CancellationToken.None));
                    byte[] bytes = asJpeg ? await Task.Run(() => jpeg!(picture.Pixels, picture.Width, picture.Height)) : Png(picture);
                    await using var stream = await folder.Create($"{stem}-page-{page + 1:000}.{(asJpeg ? "jpg" : "png")}");
                    await stream.WriteAsync(bytes);
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                App.Host.Log(ex);
                _wrong.Say(W["DocumentTools_Failed"] + " " + ex.Message);
                return;
            }
            App.Close(this);
            App.Toast(W.Of("St_Saved", folder.Name));
        }

        private static byte[] Png(Picture picture)
        {
            using var bitmap = ScanPage.Show(picture);
            using var memory = new MemoryStream();
            bitmap.Save(memory, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            return memory.ToArray();
        }
    }

    /// <summary>The content as Word, Excel, PowerPoint, HTML, Markdown, text, JSON or EPUB, the formats and layouts the
    /// desktop's Export document offers.</summary>
    internal sealed class ExportDocumentPage : Page
    {
        internal static readonly (string Label, PdfStructuredExportFormat Format)[] Formats =
        [
            ("Word (.docx)", PdfStructuredExportFormat.WordDocument), ("Excel (.xlsx)", PdfStructuredExportFormat.Spreadsheet),
            ("PowerPoint (.pptx)", PdfStructuredExportFormat.Presentation), ("HTML (.html)", PdfStructuredExportFormat.Html),
            ("Markdown (.md)", PdfStructuredExportFormat.Markdown), ("Plain text (.txt)", PdfStructuredExportFormat.PlainText),
            ("JSON (.json)", PdfStructuredExportFormat.Json), ("EPUB (.epub)", PdfStructuredExportFormat.Epub),
        ];

        private readonly StackPanel _body = new();
        private readonly TextBox _range;
        private readonly Control _rangeField;
        private readonly TextBlock _wrong;
        private PdfStructuredExportFormat _format = PdfStructuredExportFormat.WordDocument;
        private PdfOfficeExportMode _mode = PdfOfficeExportMode.Editable;

        internal ExportDocumentPage(AppView app) : base(app)
        {
            _wrong = Wrong();
            _range = K.Box("");
            Avalonia.Automation.AutomationProperties.SetName(_range, W["Stamp_Pages"]);
            _rangeField = K.Field(_range);
            _rangeField.Margin = new(0, 4, 0, 0);
            Fill();
            Child = Titled(W["ExportDoc_Suffix"], _body, K.Act("tick", W["ExportImg_Export"], () => _ = Export()));
        }

        private bool HasLayout => _format is PdfStructuredExportFormat.WordDocument or PdfStructuredExportFormat.Presentation;

        private void Fill()
        {
            _body.Children.Clear();
            _body.Children.Add(Pick(W["ExportImg_Format"], Formats.Select(f => f.Format), () => _format, f => Formats.First(x => x.Format == f).Label,
                f => { _format = f; Fill(); }));
            if (HasLayout)
                _body.Children.Add(Pick(W["ExportDoc_Layout"], new[] { PdfOfficeExportMode.Editable, PdfOfficeExportMode.PageImages }, () => _mode,
                    m => W[m == PdfOfficeExportMode.Editable ? "ExportDoc_Editable" : "ExportDoc_PageImages"], m => { _mode = m; Fill(); }));
            _body.Children.Add(Label("Stamp_Pages"));
            _body.Children.Add(_rangeField);
            var blank = K.Text(W["Print_PagesHint"], 14, "MutedTextBrush");
            blank.Margin = new(0, 4, 0, 0);
            _body.Children.Add(blank);
            var hint = K.Text(W[HasLayout && _mode == PdfOfficeExportMode.PageImages ? "ExportDoc_PageImagesHint" : "ExportDoc_Hint"], 14, "MutedTextBrush");
            hint.Margin = new(0, 8, 0, 0);
            _body.Children.Add(hint);
            _body.Children.Add(_wrong);
        }

        internal void Choose(PdfStructuredExportFormat format, PdfOfficeExportMode mode = PdfOfficeExportMode.Editable) { (_format, _mode) = (format, mode); Fill(); }

        internal Task Exporting { get; private set; } = Task.CompletedTask;

        internal Task Export() => Exporting = Run();

        private async Task Run()
        {
            var file = App.Reading!.File;
            var pages = Burning.Range(_range.Text, file.Pages.Count);
            if (pages.Count == 0) { _wrong.Say(W["InvalidRange"]); return; }
            bool all = pages.Count == file.Pages.Count;
            var step = PdfStructuredExportMacro.Step(_format, all ? null : pages, HasLayout ? _mode : PdfOfficeExportMode.Editable);
            byte[] source = file.Bytes;
            var (format, mode) = (_format, HasLayout ? _mode : PdfOfficeExportMode.Editable);
            PdfStructuredExportReport losses;
            try { losses = await Task.Run(() => PdfStructuredExport.InspectLosses(PdfDocument.Open(source), format, all ? null : pages, officeMode: mode)); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                App.Host.Log(ex);
                _wrong.Say(W["DocumentTools_Failed"] + " " + ex.Message);
                return;
            }
            if (!losses.IsLossless && !await Dialogs.Ask(App, W["ExportDoc_Suffix"], Losses(losses), "saveas", W["Crash_Continue"])) return;
            byte[] made;
            try { made = (await Task.Run(() => PdfStructuredExportMacro.Execute(step, source))).ToArray(); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                App.Host.Log(ex);
                _wrong.Say(W["DocumentTools_Failed"] + " " + ex.Message);
                return;
            }
            if (await ToolCards.Write(App, ToolCards.Stem(App) + PdfStructuredExportMacro.Extension(_format), made)) App.Close(this);
        }

        /// <summary>What the export leaves out, page by page, as the desktop's review lists it.</summary>
        internal string Losses(PdfStructuredExportReport report)
        {
            var text = new System.Text.StringBuilder(string.Format(CultureInfo.CurrentCulture, W["ExportLoss_Summary"], report.Findings.Count));
            foreach (var finding in report.Findings)
            {
                string key = finding.Code switch
                {
                    "VectorContentNotExported" => "ExportLoss_Vector",
                    "TextDirectionNotPreserved" => "ExportLoss_Direction",
                    "LinkContentNotExported" => "ExportLoss_Link",
                    "ImageContentNotExported" => "ExportLoss_Image",
                    "PageImagesNotEditable" => "ExportDoc_PageImagesHint",
                    _ => "ExportLoss_Unknown",
                };
                string message = W[key] + (key == "ExportLoss_Unknown" ? " (" + finding.Code + ")" : "");
                text.AppendLine().AppendLine().Append(string.Format(CultureInfo.CurrentCulture, W["ExportLoss_Row"],
                    string.Format(CultureInfo.CurrentCulture, W["PageLabel"], finding.PageIndex + 1), finding.Count, message));
            }
            return text.ToString();
        }
    }
}
