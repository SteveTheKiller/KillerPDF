// Portable mode, as KillerPDF-Portable.exe has it on Windows: a KillerPDF-Data folder beside the file people start keeps every
// setting, signature, stamp and macro there. On Linux it is the folder's presence that turns it on.
namespace KillerPDF;

internal static class PortableData
{
    internal const string Folder = "KillerPDF-Data";

    /// <summary>The file the data folder sits beside, or null when there is none: the AppImage, whose own files are mounted
    /// somewhere new each run, or else this copy's KillerPDF file.</summary>
    internal static string? Launcher(string? appImage, string executable, Func<string, bool> folderExists)
    {
        string launcher = appImage ?? executable;
        int slash = launcher.LastIndexOf('/');   // Linux paths, also when the tests read this on Windows
        return slash > 0 && folderExists(launcher[..(slash + 1)] + Folder) ? launcher : null;
    }
}
