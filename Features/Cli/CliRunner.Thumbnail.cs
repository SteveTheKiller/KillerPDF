using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using KillerPdf.Engine.Formats.Epub;
using KillerPDF.Services;

namespace KillerPDF.Features
{
    // The first page of a PDF, EPUB or DjVu file as a small PNG. The Linux packages name this command in their thumbnailer
    // entry (Linux/Thumbnailer), so GNOME Files, Dolphin, Nemo and Caja show the page instead of a plain icon.
    internal static partial class CliRunner
    {
        private const string ThumbnailUsage = "Usage: KillerPDF.exe --thumbnail <in.pdf|in.epub|in.djvu|in.djv> <out.png> [--size <px>]";
        private const int DefaultThumbnailSize = 256, LargestThumbnailSize = 2048;

        // ============================================================
        // --thumbnail <in> <out.png> [--size <px>]
        // ============================================================
        private static int CliThumbnail(List<string> pos, Dictionary<string, string> options, TextWriter con)
        {
            if (pos.Count != 2) { con.WriteLine(ThumbnailUsage); return 2; }
            string inPath = Path.GetFullPath(pos[0]), outPath = Path.GetFullPath(pos[1]);
            if (!File.Exists(inPath)) { con.WriteLine($"Input not found: {inPath}"); return 2; }
            if (PathCase.SameFile(inPath, outPath)) { con.WriteLine("The thumbnail cannot replace the file it is drawn from."); return 2; }
            int size = DefaultThumbnailSize;
            if (options.TryGetValue("--size", out string? sizeRaw)
                && (!int.TryParse(sizeRaw.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out size)
                    || size < 1 || size > LargestThumbnailSize))
            {
                con.WriteLine($"--size must be a whole number of pixels from 1 to {LargestThumbnailSize}.");
                return 2;
            }
            string extension = Path.GetExtension(inPath).ToLowerInvariant();
            // The file manager picks the thumbnailer by what a file is, so a PDF with another name is known by its header,
            // which PDF readers look for in the first 1024 bytes.
            if (extension is not (".pdf" or ".epub" or ".djvu" or ".djv") && StartsAsPdf(inPath)) extension = ".pdf";
            if (extension is not (".pdf" or ".epub" or ".djvu" or ".djv"))
            {
                con.WriteLine("The input must be a .pdf, .epub, .djvu or .djv file.");
                return 2;
            }

            PdfRenderedPage page;
            try
            {
                page = extension == ".pdf" ? PdfThumbnail(inPath, size) : BookThumbnail(inPath, size);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                con.WriteLine("Could not draw the first page: " + BatchRunner.FlattenBatchDetail(ex.Message));
                return 1;
            }
            CliEnsureParentDir(outPath);
            AtomicFileOutput.Write(outPath, BitmapHelpers.RenderToPng(page.Pixels, page.Width, page.Height, 96));
            return 0;
        }

        private static bool StartsAsPdf(string path)
        {
            try
            {
                using var file = File.OpenRead(path);
                byte[] head = new byte[1024];
                int read = file.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
                return head.AsSpan(0, read).IndexOf("%PDF-"u8) >= 0;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        }

        private static PdfRenderedPage PdfThumbnail(string path, int size)
        {
            using var session = PdfPageRenderSession.OpenEngineFirst(path, 1, null);
            if (session.PageCount == 0) throw new InvalidDataException("The file has no pages.");
            return session.RenderFitted(0, size);
        }

        private static PdfRenderedPage BookThumbnail(string path, int size)
        {
            EpubLayoutOptions? layout = null;
            if (NativeOpen.IsEpubPath(path))
            {
                // The font Convert to PDF uses. The book's first chapter is laid out; the rest is never needed.
                var face = PdfEngineIntegration.LoadTextFont("Segoe UI", "A", bold: false, italic: false)
                    ?? throw new NotSupportedException(CliText("Str_Convert_FontUnavailable"));
                layout = new EpubLayoutOptions(800, 1000, face.Font)
                {
                    FontFaceResolver = PdfEngineIntegration.EpubFontFaceResolver(face.Family),
                    IsolateChapterFailures = true,
                    UnavailableChapterLabel = CliText("Str_Epub_ChapterUnavailable"),
                    TextFallbackFamilies = PdfEngineIntegration.EpubTextFamilies(face.Family)
                };
            }
            using var source = NativeOpen.Open(path, layout, inBackground: true);
            if (source.PageCount == 0) throw new InvalidDataException("The book has no pages.");
            using var revision = source.CaptureReadRevision();
            using var lease = revision.Rent();
            var (width, height) = lease.Dimensions(0, size, size);
            return lease.RenderRegion(0, size, size, 0, 0, width, height);
        }
    }
}
