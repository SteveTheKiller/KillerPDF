using Xunit;

namespace KillerPDF.Tests;

/// <summary>On Linux the scan window offers page size, brightness and contrast, which the Windows driver's own window
/// has, from what <c>scanimage -A</c> says the scanner takes (Linux/Platform/ScanChoices.cs).</summary>
public sealed class LinuxScanChoicesTests
{
    // SANE's test backend, as scanimage -A prints it on Ubuntu 26.04.
    private const string TestBackend = """
          Geometry:
            -l 0..200mm (in steps of 1) [0]
                Top-left x position of scan area.
            -t 0..200mm (in steps of 1) [0]
                Top-left y position of scan area.
            -x 0..200mm (in steps of 1) [80]
                Width of scan-area.
            -y 0..200mm (in steps of 1) [100]
                Height of scan-area.
        """;

    // A letter-width flatbed with enhancement options, in the same shape.
    private const string Flatbed = """
          Geometry:
            -l 0..215.9mm [0]
            -t 0..297.011mm [0]
            -x 0..215.9mm [215.9]
            -y 0..297.011mm [297.011]
          Enhancement:
            --brightness -100..100% (in steps of 1) [0]
                Controls the brightness of the acquired image.
            --contrast -100..100% (in steps of 1) [inactive]
                Controls the contrast of the acquired image.
        """;

    [Fact]
    public void TheScanAreaIsWhatTheGlassReaches()
    {
        Assert.Equal((0, 200, 80), ScanChoices.Range(TestBackend, "-x"));
        Assert.Equal((0, 297.011, 297.011), ScanChoices.Range(Flatbed, "-y"));
    }

    [Fact]
    public void BrightnessIsReadAndAnInactiveOrMissingOptionIsNot()
    {
        Assert.Equal((-100, 100, 0), ScanChoices.Range(Flatbed, "--brightness"));
        Assert.Null(ScanChoices.Range(Flatbed, "--contrast"));
        Assert.Null(ScanChoices.Range(TestBackend, "--brightness"));
    }

    [Fact]
    public void ARangeWhoseNumbersDoNotReadIsNotOffered()
    {
        // The pattern takes digits and dots, so a backend's "1.2.3" matches it but is no number.
        Assert.Null(ScanChoices.Range("    --brightness 1.2.3..100% [0]\n", "--brightness"));
    }

    [Fact]
    public void OnlyThePageSizesThatFitTheGlassAreOffered()
    {
        Assert.Equal(["A4", "A5", "Letter"], ScanChoices.PageSizes(215.9, 297.011));
        Assert.Equal(["A4", "A5", "Letter", "Legal"], ScanChoices.PageSizes(215.9, 355.6));
        Assert.Empty(ScanChoices.PageSizes(200, 200));
    }

    [Fact]
    public void APageSizeScansFromTheCornerAndTheFullAreaSetsNothing()
    {
        Assert.Equal(["-l", "0", "-t", "0", "-x", "210", "-y", "297"], ScanChoices.Arguments("A4", null, null));
        Assert.Equal(["-l", "0", "-t", "0", "-x", "215.9", "-y", "279.4", "--brightness=20", "--contrast=-10"], ScanChoices.Arguments("Letter", 20, -10));
        Assert.Empty(ScanChoices.Arguments(null, null, null));
    }

    [Fact]
    public void ASavedChoiceComesBackOnlyWhenTheScannerStillTakesIt()
    {
        Assert.Equal(("Letter", 20, null), ScanChoices.Restore("Letter\n20\n-10", Flatbed));
        Assert.Equal((null, null, null), ScanChoices.Restore("Legal\n150\n", Flatbed));
        Assert.Equal((null, null, null), ScanChoices.Restore("A4\n20\n20", TestBackend));
        Assert.Equal((null, null, null), ScanChoices.Restore(null, Flatbed));
    }
}
