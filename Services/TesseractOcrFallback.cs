using KillerPdf.Engine.Documents;
using Tesseract;

namespace KillerPDF.Services
{
    internal sealed class TesseractOcrFallback : IDisposable
    {
        private readonly string _dataPath;
        private readonly string _language;
        private readonly bool _usesDefaultDataPath;
        private TesseractEngine? _engine;

        internal TesseractOcrFallback(
            string dataPath, string language, bool usesDefaultDataPath)
        {
            _dataPath = dataPath;
            _language = language;
            _usesDefaultDataPath = usesDefaultDataPath;
        }

        internal PdfOcrResult Recognize(PdfOcrPreparedImage image,
            string? characterWhitelist, CancellationToken cancellationToken)
        {
            TesseractEngine engine = NativeEngine();
            bool restricted = !string.IsNullOrEmpty(characterWhitelist);
            if (restricted)
                engine.SetVariable("tessedit_char_whitelist", characterWhitelist);
            try
            {
                using Pix pix = CreateGrayscalePix(image, cancellationToken);
                string text;
                float confidence;
                List<PdfOcrPixelWord> words;
                // Tesseract allows one live page per engine, so each pass is disposed before the next starts.
                using (Page page = engine.Process(pix))
                {
                    text = page.GetText() ?? "";
                    confidence = page.GetMeanConfidence();
                    words = ReadWords(page);
                }
                // A whitelisted read is a small field crop; a second pass there only costs time.
                if (restricted) return new PdfOcrResult(text, confidence, words);

                cancellationToken.ThrowIfCancellationRequested();
                // The words already read are painted out first, so the sparse pass only recognizes what is left.
                List<PdfOcrPixelWord> sparse;
                using (Pix leftover = CreateGrayscalePix(image, cancellationToken, words))
                using (Page page = engine.Process(leftover, PageSegMode.SparseText))
                    sparse = ReadWords(page);
                return MergeSparseWords(text, confidence, words, sparse);
            }
            finally
            {
                if (restricted)
                    engine.SetVariable("tessedit_char_whitelist", string.Empty);
            }
        }

        private static List<PdfOcrPixelWord> ReadWords(Page page)
        {
            var words = new List<PdfOcrPixelWord>();
            using var iter = page.GetIterator();
            iter.Begin();
            do
            {
                if (iter.TryGetBoundingBox(PageIteratorLevel.Word, out var bounds))
                {
                    string word = iter.GetText(PageIteratorLevel.Word) ?? "";
                    if (!string.IsNullOrWhiteSpace(word) && bounds.X2 > bounds.X1 && bounds.Y2 > bounds.Y1)
                    {
                        words.Add(new PdfOcrPixelWord(word,
                            iter.GetConfidence(PageIteratorLevel.Word) / 100f,
                            bounds.X1, bounds.Y1, bounds.X2, bounds.Y2));
                    }
                }
            }
            while (iter.Next(PageIteratorLevel.Word));
            return words;
        }

        // Issue #543: the automatic page layout reads prose in the right order, but it throws away narrow columns of
        // numbers beside their descriptions, such as account codes on a coding sheet. Sparse text finds every word
        // without layout analysis. A sparse word joins the result only when it is confident, holds a letter or digit,
        // and covers no word the automatic pass already read; it goes in beside the words on its own line, so the
        // text layer and the extracted text read the code before its description.
        private const float SparseWordConfidence = 0.6f;
        private const double DuplicateOverlap = 0.3;

        internal static PdfOcrResult MergeSparseWords(string text, float confidence,
            IReadOnlyList<PdfOcrPixelWord> words, IReadOnlyList<PdfOcrPixelWord> sparse)
        {
            var merged = new List<PdfOcrPixelWord>(words);
            bool added = false;
            foreach (PdfOcrPixelWord extra in sparse)
            {
                if (extra.Confidence < SparseWordConfidence || !extra.Text.Any(char.IsLetterOrDigit)) continue;
                if (merged.Any(word => Overlap(word, extra) > DuplicateOverlap)) continue;
                merged.Insert(InsertionIndex(merged, extra), extra);
                added = true;
            }
            if (!added) return new PdfOcrResult(text, confidence, words);
            return new PdfOcrResult(JoinLines(merged), confidence, merged);
        }

        // Before the first word on the same line that starts to its right, else after the line's last word, else at the end.
        private static int InsertionIndex(List<PdfOcrPixelWord> words, PdfOcrPixelWord extra)
        {
            int lastOnLine = -1;
            for (int i = 0; i < words.Count; i++)
            {
                if (!SameLine(words[i], extra)) continue;
                if (words[i].Left >= extra.Right) return i;
                lastOnLine = i;
            }
            return lastOnLine >= 0 ? lastOnLine + 1 : words.Count;
        }

        private static string JoinLines(IReadOnlyList<PdfOcrPixelWord> words)
        {
            var text = new System.Text.StringBuilder();
            for (int i = 0; i < words.Count; i++)
            {
                if (i > 0) text.Append(SameLine(words[i - 1], words[i]) ? " " : Environment.NewLine);
                text.Append(words[i].Text);
            }
            return text.ToString();
        }

        private static bool SameLine(PdfOcrPixelWord a, PdfOcrPixelWord b)
        {
            int shared = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);
            return shared * 2 > Math.Min(a.Bottom - a.Top, b.Bottom - b.Top);
        }

        // Shared area over the smaller box, so a sparse "HA:" covering an automatic ":" counts as the same word.
        private static double Overlap(PdfOcrPixelWord a, PdfOcrPixelWord b)
        {
            long width = Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left);
            long height = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);
            if (width <= 0 || height <= 0) return 0;
            long smaller = Math.Min((long)(a.Right - a.Left) * (a.Bottom - a.Top), (long)(b.Right - b.Left) * (b.Bottom - b.Top));
            return (double)(width * height) / smaller;
        }

        private static unsafe Pix CreateGrayscalePix(PdfOcrPreparedImage image,
            CancellationToken cancellationToken, IReadOnlyList<PdfOcrPixelWord>? paintOut = null)
        {
            Pix pix = Pix.Create(image.Width, image.Height, 8);
            PixData data = pix.GetData();
            uint* start = (uint*)data.Data.ToPointer();
            ReadOnlySpan<byte> pixels = image.Pixels.Span;
            for (int y = 0; y < image.Height; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                uint* row = start + y * data.WordsPerLine;
                int source = y * image.Width;
                for (int x = 0; x < image.Width; x++)
                    PixData.SetDataByte(row, x, pixels[source + x]);
            }
            if (paintOut is not null)
                foreach (PdfOcrPixelWord word in paintOut)
                    for (int y = Math.Max(0, word.Top); y < Math.Min(image.Height, word.Bottom); y++)
                    {
                        uint* row = start + y * data.WordsPerLine;
                        for (int x = Math.Max(0, word.Left); x < Math.Min(image.Width, word.Right); x++)
                            PixData.SetDataByte(row, x, 255);
                    }
            return pix;
        }

        // Tesseract's default is one Otsu threshold for the whole page. A gray scanned sheet or photo on a
        // white page splits at the paper's edge, so every word on the sheet is lost. Sauvola thresholds
        // each neighborhood against its own background.
        private const int SauvolaThreshold = 2;

        private TesseractEngine NativeEngine()
        {
            if (_engine is not null) return _engine;
            if (_usesDefaultDataPath) OcrNativeBootstrap.EnsureReady();
            var engine = new TesseractEngine(_dataPath, _language, EngineMode.Default);
            engine.SetVariable("thresholding_method", SauvolaThreshold);
            return _engine = engine;
        }

        public void Dispose() => _engine?.Dispose();
    }
}
