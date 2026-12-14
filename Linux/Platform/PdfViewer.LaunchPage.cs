using KillerPDF.Services;

namespace KillerPDF.Controls;

public partial class PdfViewer
{
    // The pages a launch asked for, by file, until each file's document is on screen.
    private readonly Dictionary<string, int> _launchPages = [];

    /// <summary>Has the file open at this page, counted from 1, in place of the one it was left at.</summary>
    internal void OpenAtPage(string file, int page) => _launchPages[file] = page;

    private void TakeLaunchPage(ref int initialPage, ref double? restoreVerticalOffset)
    {
        if (_originalFile is not { } file || !_launchPages.Remove(file, out int page)) return;
        initialPage = LaunchTarget.PageIndex(page, ReadPageCount);
        restoreVerticalOffset = null;
    }
}
