using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

// KillerPDF remembers where each file was left (fit, zoom, view, page, scroll) so reopening it lands in the same
// place. That list names the files, so "Don't remember recently opened files" has to cover it too.
public sealed class DocStateHistoryTests
{
    [Fact]
    public void NothingIsKeptWhileRecentFilesAreOff()
    {
        string saved = "C:\\a.pdf|Width|1|Continuous|3\nC:\\b.pdf|Page|1.5|Single|0";

        Assert.Null(DocStateHistory.Remember(saved, "C:\\c.pdf", "C:\\c.pdf|Width|1|Continuous|7", noRecentFiles: true));
        Assert.Null(DocStateHistory.Remember(null, "C:\\c.pdf", "C:\\c.pdf|Width|1|Continuous|7", noRecentFiles: true));
    }

    [Fact]
    public void TheNewestStateGoesFirstAndReplacesTheSameFilesOlderOne()
    {
        string saved = "C:\\a.pdf|Width|1|Continuous|3\nc:\\B.PDF|Page|1.5|Single|0";

        string? kept = DocStateHistory.Remember(saved, "C:\\b.pdf", "C:\\b.pdf|Width|2|Continuous|9", noRecentFiles: false);

        Assert.Equal("C:\\b.pdf|Width|2|Continuous|9\nC:\\a.pdf|Width|1|Continuous|3", kept);
    }

    [Fact]
    public void OnlyTheFortyMostRecentFilesAreKept()
    {
        string saved = string.Join("\n", Enumerable.Range(0, 40).Select(i => $"C:\\{i}.pdf|Width|1|Continuous|0"));

        string[] kept = DocStateHistory.Remember(saved, "C:\\new.pdf", "C:\\new.pdf|Width|1|Continuous|0", noRecentFiles: false)!
            .Split('\n');

        Assert.Equal(40, kept.Length);
        Assert.StartsWith("C:\\new.pdf|", kept[0]);
        Assert.StartsWith("C:\\38.pdf|", kept[^1]);
    }
}
