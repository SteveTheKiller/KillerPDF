using System.Globalization;
using KillerPdf.Engine.Documents;
using KillerPDF.Services;

namespace KillerPDF.Screens
{
    /// <summary>Reads the words on a picture of a page, with where each one is. One reader reads one page at a time.</summary>
    internal interface IPageReader : IDisposable
    {
        /// <summary>The picture is BGRA, as the pages are drawn.</summary>
        PdfOcrResult Read(byte[] bgra, int width, int height, CancellationToken cancel);
    }

    /// <summary>The Windows app's own reading (Services/TesseractOcrFallback.cs): the page made gray, its
    /// background evened out and its rules taken off, then Tesseract twice. The library comes with the app.</summary>
    internal sealed class TesseractReader(string folder, string languages) : IPageReader
    {
        private static readonly PdfOcrOptions Raster = new(["und"], deskew: false, correctOrientation: false, detectPageSegments: false);
        private readonly TesseractOcrFallback _tesseract = new(folder, languages, usesDefaultDataPath: false);

        public PdfOcrResult Read(byte[] bgra, int width, int height, CancellationToken cancel)
        {
            var prepared = PdfOcrImagePreprocessor.PrepareBgra(bgra, width, height, Raster, cancel);
            cancel.ThrowIfCancellationRequested();
            return _tesseract.Recognize(prepared, null, cancel);
        }

        public void Dispose() => _tesseract.Dispose();
    }

    /// <summary>The languages pages can be read in: the Windows app's list, one for each language the app speaks.
    /// None comes with the app. Each is downloaded the first time it is wanted, from the same place as on
    /// Windows, and kept.</summary>
    internal static class OcrLanguages
    {
        private const string ChosenSetting = "OcrLanguages", BestSetting = "OcrHighQuality", BestKept = "OcrHqLanguages";

        internal static string Folder(Host host) => Path.Combine(host.DataFolder, "tessdata");

        internal static string File(Host host, string code) => Path.Combine(Folder(host), code + ".traineddata");

        internal static bool Has(Host host, string code) => System.IO.File.Exists(File(host, code));

        internal static IEnumerable<string> Codes => OcrCatalog.Languages.Select(l => l.Code);

        /// <summary>The app's language that a reading language belongs to, such as HeIL for heb.</summary>
        internal static string? Speaker(string code)
        {
            string? tag = OcrCatalog.LocaleToCode.FirstOrDefault(l => l.Code == code).Locale;
            return tag == null ? null : Words.Languages.FirstOrDefault(l => l.File == tag).Name;
        }

        /// <summary>What the language calls itself, without a country: a page is read in English, not in the
        /// English of one place. Chinese keeps its two scripts apart.</summary>
        internal static string NameOf(string code)
        {
            string? tag = OcrCatalog.LocaleToCode.FirstOrDefault(l => l.Code == code).Locale;
            if (tag == null) return OcrCatalog.Languages.FirstOrDefault(l => l.Code == code).Name ?? code;
            var culture = CultureInfo.GetCultureInfo(tag);
            if (!culture.IsNeutralCulture) culture = culture.Parent;
            string name = culture.NativeName;
            return name.Length == 0 ? tag : char.ToUpper(name[0], culture) + name[1..];
        }

        /// <summary>The languages the pages are read in. At first that is the language the app is in.</summary>
        internal static List<string> Chosen(Words words)
        {
            string? kept = Settings.Get(ChosenSetting);
            string first = OcrCatalog.LocaleToCode.FirstOrDefault(l => l.Locale == words.Tag).Code ?? "eng";
            var chosen = (kept ?? first).Split('+', StringSplitOptions.RemoveEmptyEntries).Where(OcrCatalog.IsModelCode).Distinct().ToList();
            return chosen.Count > 0 ? chosen : [first];
        }

        internal static void Choose(IEnumerable<string> codes) => Settings.Set(ChosenSetting, string.Join("+", codes));

        /// <summary>The larger, more accurate models (tessdata_best) are downloaded instead of the quick ones.</summary>
        internal static bool Best
        {
            get => Settings.Get(BestSetting) == "1";
            set => Settings.Set(BestSetting, value ? "1" : "0");
        }

        /// <summary>The languages whose kept model is the larger one.</summary>
        internal static HashSet<string> KeptBest() => [.. (Settings.Get(BestKept) ?? "").Split('+', StringSplitOptions.RemoveEmptyEntries)];

        internal static void MarkBest(string code, bool best)
        {
            var kept = KeptBest();
            if (best) kept.Add(code); else kept.Remove(code);
            Settings.Set(BestKept, string.Join("+", kept));
        }

        internal static string Address(string code, bool best) => OcrCatalog.LanguageDataUrl(code, best);

        // The largest tessdata_best model is well under this; anything bigger is not a model.
        private const long Largest = 256L * 1024 * 1024;

        /// <summary>Downloads a file into place. It is written beside it first and moved in only when it is
        /// whole, so a download that stops leaves nothing behind. Progress gets what came and what is to come.</summary>
        internal static async Task Download(string address, string into, Action<long, long?> progress, CancellationToken cancel)
        {
            string part = into + "." + Guid.NewGuid().ToString("N") + ".part";
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            deadline.CancelAfter(TimeSpan.FromMinutes(15));
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(100) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("KillerPDF-OCR");
                using (var answer = await http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, deadline.Token))
                {
                    answer.EnsureSuccessStatusCode();
                    long? whole = answer.Content.Headers.ContentLength;
                    if (whole > Largest) throw new InvalidDataException(address);
                    await using var from = await answer.Content.ReadAsStreamAsync(deadline.Token);
                    await using var to = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
                    var buffer = new byte[81920];
                    long read = 0;
                    int n;
                    while ((n = await from.ReadAsync(buffer, deadline.Token)) > 0)
                    {
                        if (n > Largest - read) throw new InvalidDataException(address);
                        await to.WriteAsync(buffer.AsMemory(0, n), deadline.Token);
                        progress(read += n, whole);
                    }
                }
                System.IO.File.Move(part, into, overwrite: true);
            }
            finally
            {
                try { System.IO.File.Delete(part); } catch (IOException) { }
            }
        }
    }
}

// Services/TesseractOcrFallback.cs checks that Windows has unpacked its own Tesseract. The phone's comes in the APK.
namespace KillerPDF.Services
{
    internal static class OcrNativeBootstrap
    {
        internal static void EnsureReady() { }
    }
}
