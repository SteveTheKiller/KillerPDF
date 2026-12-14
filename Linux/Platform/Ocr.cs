// Scanned pages are read by the distribution's own Tesseract (Compat/Tesseract.cs), so there is nothing to unpack. The language
// data is downloaded when it is first needed, as on Windows, and kept with the app's other files.
namespace KillerPDF.Services;

internal static class OcrNativeBootstrap
{
    internal const string Missing = "Reading scanned pages needs Tesseract 5, which is not installed. The package is called libtesseract5 on Debian and Ubuntu, tesseract-libs on Fedora and tesseract on Arch.";

    /// <summary>The same in the app's language, for a window.</summary>
    internal static string MissingText => LinuxText.NeedsPackage("Tesseract 5", "libtesseract5", "tesseract-libs", "tesseract");

    internal static bool Installed => Tesseract.Library.Installed;
    internal static string TessDataDir => AppDataPaths.TessDataDirectory;

    internal static string EnsureLanguageData()
    {
        System.IO.Directory.CreateDirectory(TessDataDir);
        return TessDataDir;
    }

    internal static void EnsureReady()
    {
        if (!Installed) throw new DllNotFoundException(Missing);
    }
}
