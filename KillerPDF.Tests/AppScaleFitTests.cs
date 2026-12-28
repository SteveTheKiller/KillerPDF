using KillerPDF.Controls;
using Xunit;

namespace KillerPDF.Tests;

// SN01 M5: at 250% app size the rail's icons ran up over its chevron, and a message such as "This
// paragraph cannot be edited" opened at 100%.
public sealed class AppScaleFitTests
{
    // The rail's eleven icons and their gaps, in the rail's own units, below a sidebar shown at 250%.
    private const double IconsHeight = 340;

    [Theory]
    [InlineData(800 / 2.5 - 36)]
    [InlineData(500 / 2.5 - 36)]
    public void TheRailsIconsFitBelowItsChevron(double below)
    {
        double scale = ScaledDialogFit.RailScale(below, IconsHeight);

        Assert.True(IconsHeight * scale <= below + 0.001, $"{IconsHeight * scale} of icons in {below}.");
        Assert.True(scale > 0);
    }

    [Fact]
    public void IconsThatFitKeepTheirSize() =>
        Assert.Equal(1, ScaledDialogFit.RailScale(600, IconsHeight));
}
