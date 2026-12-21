using Xunit;

namespace KillerPDF.Tests;

/// <summary>On Linux the print window offers two-sided printing when <c>lpoptions -l</c> shows the printer can, under any
/// of the names CUPS itself turns a job's sides into (Linux/Platform/PrinterSides.cs).</summary>
public sealed class LinuxPrinterSidesTests
{
    [Theory]
    [InlineData("Duplex")]
    [InlineData("EFDuplex")]
    [InlineData("EFDuplexing")]
    [InlineData("KD03Duplex")]
    [InlineData("JCLDuplex")]
    public void EveryDuplexNameCupsMapsSidesToOffersTwoSided(string key)
    {
        var sides = PrinterSides.Read(key, ["*None", "DuplexNoTumble", "DuplexTumble"]);

        Assert.NotNull(sides);
        Assert.True(sides.Value.TwoSided);
        Assert.Equal(PrinterSide.One, sides.Value.InUse);
    }

    [Fact]
    public void AQueueWithNoDriverNamesItsSidesTheWayIppDoes()
    {
        var sides = PrinterSides.Read("sides", ["one-sided", "*two-sided-long-edge", "two-sided-short-edge"]);

        Assert.NotNull(sides);
        Assert.True(sides.Value.TwoSided);
        Assert.Equal(PrinterSide.Long, sides.Value.InUse);
    }

    [Fact]
    public void ShortEdgeInUseIsReadUnderEitherName()
    {
        Assert.Equal(PrinterSide.Short, PrinterSides.Read("Duplex", ["None", "DuplexNoTumble", "*DuplexTumble"])!.Value.InUse);
        Assert.Equal(PrinterSide.Short, PrinterSides.Read("sides", ["one-sided", "two-sided-long-edge", "*two-sided-short-edge"])!.Value.InUse);
    }

    [Fact]
    public void ADuplexOptionWithOnlyOneSideOffersNoTwoSided()
    {
        Assert.False(PrinterSides.Read("Duplex", ["*None"])!.Value.TwoSided);
        Assert.False(PrinterSides.Read("sides", ["*one-sided"])!.Value.TwoSided);
    }

    [Fact]
    public void AnyOtherOptionIsNotAboutSides()
    {
        Assert.Null(PrinterSides.Read("InputSlot", ["*Auto", "Tray1"]));
        Assert.True(PrinterSides.IsSides("EFDuplex"));
        Assert.False(PrinterSides.IsSides("ColorModel"));
    }
}
