using System.IO;
using KillerPDF.Services;
using KillerPdf.Engine.Filters;
using Xunit;

namespace KillerPDF.Tests;

// The footer says in the user's language that a page can't be shown. The engine's own English sentences never
// reach it, and neither does the list of row failures a large paint collects.
public sealed class PageProblemTests
{
    private static string Loc(string key) => key + " {0}";

    public static TheoryData<Exception> FromTheFile() =>
    [
        new FormatException("A calculator stack underflowed."),
        new NotSupportedException("Calculator operator nonsense is not implemented."),
        new InvalidDataException("bad"),
        new PdfFilterException("bad"),
        new AggregateException(new FormatException("a"), new FormatException("b")),
        new AggregateException(new AggregateException(new NotSupportedException("a")))
    ];

    [Theory]
    [MemberData(nameof(FromTheFile))]
    public void APageTheFileSpoilsIsExplainedWithoutEngineText(Exception error) =>
        Assert.Equal("Str_PageRenderError 3", PageProblem.CannotShow(error, 2, Loc));

    [Fact]
    public void AnotherFailureKeepsItsOwnReason() =>
        Assert.Equal("Str_RenderError The disk is gone.",
            PageProblem.CannotShow(new IOException("The disk is gone."), 2, Loc));

    [Fact]
    public void APartlyShownPageSaysSo() =>
        Assert.Equal("Str_PageIncomplete 3", PageProblem.Incomplete(2, Loc));

    [Fact]
    public void TheViewerShowsNoEngineText()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "KillerPDF.csproj"))) root = Path.GetDirectoryName(root)!;
        string viewer = Path.Combine(root, "Controls", "Viewer");
        Assert.Contains("PageProblem.Incomplete(page, Loc)", File.ReadAllText(Path.Combine(viewer, "PdfViewer.RenderPipeline.cs")));
        Assert.Contains("PageProblem.CannotShow(ex, pageIndex, Loc)", File.ReadAllText(Path.Combine(viewer, "PdfViewer.Viewport.cs")));
    }
}
