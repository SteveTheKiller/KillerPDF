// Whether to offer, once, to become the default PDF app, as the Windows installer does. The desktop keeps the choice
// in mimeapps.list, which xdg-mime reads and writes (DefaultPdfApp.cs asks it).
namespace KillerPDF;

internal static class DefaultPdfOffer
{
    internal const string Entry = "net.killerpdf.KillerPDF.desktop";

    /// <summary>True when the app should ask. <paramref name="currentDefault"/> is what xdg-mime names, empty when no
    /// app opens PDFs, and null when xdg-mime is missing.</summary>
    internal static bool ShouldOffer(string? currentDefault, bool alreadyAsked, bool entryInstalled) =>
        currentDefault is not null && !alreadyAsked && entryInstalled && currentDefault.Trim() != Entry;

    /// <summary>The installer's question alone. What follows it says that Windows Settings opens; here a Yes makes KillerPDF the
    /// default right away.</summary>
    internal static string Question(string installerMessage) =>
        installerMessage.IndexOfAny(['?', '؟', '？']) is >= 0 and int end ? installerMessage[..(end + 1)] : installerMessage;
}
