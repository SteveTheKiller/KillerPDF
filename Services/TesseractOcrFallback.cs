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
                // Whitelisted field reads keep their pixels untouched; flattening and rule stripping were measured on
                // whole pages only. Fills go first, so a dark cell is white before the stripper looks for rules.
                var gray = new Gray(restricted ? image.Pixels
                    : OcrRuleLines.Strip(OcrBackground.Flatten(image.Pixels.Span, image.Width, image.Height),
                        image.Width, image.Height), image.Width, image.Height);
                cancellationToken.ThrowIfCancellationRequested();
                string text;
                float confidence;
                List<PdfOcrPixelWord> words;
                // Tesseract allows one live page per engine, so each pass is disposed before the next starts.
                using (Pix pix = CreateGrayscalePix(gray, cancellationToken))
                using (Page page = engine.Process(pix))
                {
                    text = page.GetText() ?? "";
                    confidence = page.GetMeanConfidence();
                    words = ReadWords(page, gray);
                }
                // A whitelisted read is a small field crop; a second pass there only costs time.
                if (restricted) return new PdfOcrResult(text, confidence, words);

                // Rule stripping is not always enough for the automatic layout: one struck-through row in a code
                // table still made it drop every code below. The words already read are painted out, and a sparse
                // pass, which skips layout analysis, reads what is left.
                cancellationToken.ThrowIfCancellationRequested();
                var leftover = new Gray(PaintOut(gray, words), gray.Width, gray.Height);
                if (!OcrSparseWordMerge.WorthASparsePass(leftover.Pixels.Span, words))
                    return new PdfOcrResult(text, confidence, words);
                List<PdfOcrPixelWord> sparse;
                using (Pix pix = CreateGrayscalePix(leftover, cancellationToken))
                using (Page page = engine.Process(pix, PageSegMode.SparseText))
                    sparse = ReadWords(page, leftover);
                return OcrSparseWordMerge.Merge(text, confidence, words, sparse);
            }
            finally
            {
                if (restricted)
                    engine.SetVariable("tessedit_char_whitelist", string.Empty);
            }
        }

        private readonly record struct Gray(ReadOnlyMemory<byte> Pixels, int Width, int Height);

        private static byte[] PaintOut(Gray image, IReadOnlyList<PdfOcrPixelWord> words)
        {
            byte[] pixels = image.Pixels.ToArray();
            foreach (PdfOcrPixelWord word in words)
            {
                int left = Math.Clamp(word.Left, 0, image.Width), right = Math.Clamp(word.Right, 0, image.Width);
                for (int y = Math.Max(0, word.Top); y < Math.Min(image.Height, word.Bottom); y++)
                    pixels.AsSpan(y * image.Width + left, right - left).Fill(255);
            }
            return pixels;
        }

        private static List<PdfOcrPixelWord> ReadWords(Page page, Gray image)
        {
            var words = new List<PdfOcrPixelWord>();
            var squashed = new List<(int Letters, int Leading, int Trailing)>();
            var letters = new List<(int Left, int Right)>();
            using var iter = page.GetIterator();
            iter.Begin();
            do
            {
                if (iter.TryGetBoundingBox(PageIteratorLevel.Word, out var bounds))
                {
                    string word = iter.GetText(PageIteratorLevel.Word) ?? "";
                    if (!string.IsNullOrWhiteSpace(word) && bounds.X2 > bounds.X1 && bounds.Y2 > bounds.Y1)
                    {
                        float confidence = iter.GetConfidence(PageIteratorLevel.Word) / 100f;
                        letters.Clear();
                        do
                        {
                            if (iter.TryGetBoundingBox(PageIteratorLevel.Symbol, out var letter))
                                letters.Add((letter.X1, letter.X2));
                        }
                        while (!iter.IsAtFinalOf(PageIteratorLevel.Word, PageIteratorLevel.Symbol)
                            && iter.Next(PageIteratorLevel.Word, PageIteratorLevel.Symbol));
                        (int leading, int trailing) = OcrWordBoxRepair.SquashedLetters(letters);
                        words.Add(new PdfOcrPixelWord(word, confidence, bounds.X1, bounds.Y1, bounds.X2, bounds.Y2));
                        squashed.Add((letters.Count, leading, trailing));
                    }
                }
            }
            while (iter.Next(PageIteratorLevel.Word));

            // Repaired after every word is known, so each box stops at its neighbors on the same line.
            for (int i = 0; i < words.Count; i++)
            {
                (int count, int leading, int trailing) = squashed[i];
                if (leading == 0 && trailing == 0) continue;
                PdfOcrPixelWord word = words[i];
                int floor = 0, ceiling = image.Width;
                foreach (PdfOcrPixelWord other in words)
                {
                    if (ReferenceEquals(other, word) || other.Bottom <= word.Top || other.Top >= word.Bottom) continue;
                    if (other.Right <= word.Left) floor = Math.Max(floor, other.Right);
                    else if (other.Left >= word.Right) ceiling = Math.Min(ceiling, other.Left);
                }
                words[i] = OcrWordBoxRepair.Repair(word, count, leading, trailing,
                    image.Pixels.Span, image.Width, image.Height, floor, ceiling);
            }
            return words;
        }

        private static unsafe Pix CreateGrayscalePix(Gray image, CancellationToken cancellationToken)
        {
            Pix pix = Pix.Create(image.Width, image.Height, 8);
            try
            {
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
                return pix;
            }
            catch
            {
                // A cancelled read would otherwise leave the whole page's native picture behind.
                pix.Dispose();
                throw;
            }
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
            // It writes its own notes between a command's lines otherwise. On Windows it reads this name as "nul".
            engine.SetVariable("debug_file", "/dev/null");
            return _engine = engine;
        }

        public void Dispose() => _engine?.Dispose();
    }
}
