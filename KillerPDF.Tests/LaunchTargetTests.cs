using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

// #555: a launch can name the page to open at, as --page N or the file.pdf#page=N other readers take.
public sealed class LaunchTargetTests
{
    private const string Report = @"C:\Docs\report.pdf";

    private static bool Exists(string path) => path is Report or @"C:\Docs\a#b.pdf";

    // The arguments of one launch, written with | between them.
    private static string[] Args(string line) => line.Split('|');

    [Theory]
    [InlineData(Report + "|--page|49")]
    [InlineData("--page|49|" + Report)]
    [InlineData("--PAGE|49|" + Report)]
    [InlineData(Report + "#page=49")]
    [InlineData(Report + "#PAGE=49")]
    [InlineData(Report + "#zoom=100&page=49&view=Fit")]
    public void EveryFormNamesTheFileAndThePage(string line)
    {
        Assert.Equal(new LaunchTarget(Report, 49), LaunchTarget.FromArguments(Args(line), Exists));
    }

    [Fact]
    public void ThePageSwitchWinsOverTheFragment()
    {
        Assert.Equal(new LaunchTarget(Report, 7),
            LaunchTarget.FromArguments([Report + "#page=49", "--page", "7"], Exists));
    }

    [Fact]
    public void AFileWithAHashInItsNameOpensAsItIs()
    {
        Assert.Equal(new LaunchTarget(@"C:\Docs\a#b.pdf", null),
            LaunchTarget.FromArguments([@"C:\Docs\a#b.pdf"], Exists));
        Assert.Equal(new LaunchTarget(@"C:\Docs\a#b.pdf", 3),
            LaunchTarget.FromArguments([@"C:\Docs\a#b.pdf#page=3"], Exists));
    }

    [Theory]
    [InlineData(Report)]
    [InlineData(Report + "|--page")]
    [InlineData(Report + "|--page|x")]
    [InlineData(Report + "#page=")]
    [InlineData(Report + "#nameddest=intro")]
    public void NoUsablePageOpensTheFileAsUsual(string line)
    {
        Assert.Equal(new LaunchTarget(Report, null), LaunchTarget.FromArguments(Args(line), Exists));
    }

    [Fact]
    public void AMissingFileKeepsItsTextForTheOtherOpenPaths()
    {
        Assert.Equal(new LaunchTarget(@"C:\Gone.pdf#page=2", null),
            LaunchTarget.FromArguments([@"C:\Gone.pdf#page=2"], Exists));
        Assert.Null(LaunchTarget.FromArguments(["/silent", "--startup-smoke"], Exists));
    }

    [Fact]
    public void TheLanguageFileIsNotTakenForTheDocument()
    {
        Assert.Equal(new LaunchTarget(Report, null),
            LaunchTarget.FromArguments(["--lang-file", @"C:\de.xaml", Report], Exists));
    }

    // A switch's own values are never the document: the render recovery relaunch names its manifest, and the
    // test hosts name KillerPDF.dll. As in 1.9.8, only a file that leads the line opens.
    [Theory]
    [InlineData("--render-recovery|4242|" + Report + "|C:\\Kept")]
    [InlineData("--host|" + Report + "|Dark|C:\\Out")]
    [InlineData("--page|49|--startup-smoke|" + Report)]
    [InlineData("/silent|" + Report)]
    public void AFileAfterAnotherSwitchIsNotTheDocument(string line)
    {
        Assert.Null(LaunchTarget.FromArguments(Args(line), Exists));
    }

    [Fact]
    public void TheForwardedMessageReadsBackAsTheSameTarget()
    {
        var target = new LaunchTarget(Report, 49);
        Assert.Equal(Report + "#page=49", target.Message);
        Assert.Equal(target, LaunchTarget.FromText(target.Message, Exists));
        Assert.Equal(Report, new LaunchTarget(Report, null).Message);
    }

    [Theory]
    [InlineData(1, 10, 0)]
    [InlineData(49, 100, 48)]
    [InlineData(0, 10, 0)]
    [InlineData(-5, 10, 0)]
    [InlineData(500, 10, 9)]
    [InlineData(3, 0, 0)]
    public void APagePastEitherEndOpensAtTheNearestOne(int page, int count, int index)
    {
        Assert.Equal(index, LaunchTarget.PageIndex(page, count));
    }

    [Theory]
    [InlineData(Report + "|--page|49")]
    [InlineData("--page|49|" + Report)]
    public void ThePageSwitchIsNotAnUnknownSwitch(string line)
    {
        Assert.False(KillerPDF.Features.CliProtectionGate.IsUnknownSwitch(Args(line)));
    }
}
