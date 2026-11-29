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
                return OcrSparseWordMerge.Merge(text, confidence, words, sparse);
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
