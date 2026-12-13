// Scanned pages on Linux will use the distribution's own Tesseract. Until that is in, asking for OCR says so.
namespace KillerPDF.Services;

internal sealed class TesseractOcrFallback(params object?[] settings) : IDisposable
{
    internal static Exception NotPorted() => new NotSupportedException("Reading scanned pages is not in the Linux version yet.");
    internal KillerPdf.Engine.Documents.PdfOcrResult Recognize(params object?[] _) => throw NotPorted();
    public void Dispose() { }
}
internal static class OcrNativeBootstrap
{
    internal static string TessDataDir => System.IO.Path.Combine(AppContext.BaseDirectory, "tessdata");
    internal static string EnsureLanguageData() => throw TesseractOcrFallback.NotPorted();
}
