using KillerPDF.Controls;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>
/// Win+Shift+an arrow moves a maximized dialog to another monitor with the size of the one it came from. The dialog
/// takes the work area of the monitor it lands on instead, as the main window does.
/// </summary>
public sealed class DialogMaximizedPlaceTests
{
    [Fact]
    public void AMaximizedDialogTakesTheWorkAreaItLandsOn()
    {
        var place = new MaximizedPlace.WINDOWPOS { x = 2560, y = 0, cx = 2560, cy = 1400 };

        Assert.True(MaximizedPlace.TakeWorkArea(ref place, 2560, 0, 4480, 1040));

        Assert.Equal((2560, 0, 1920, 1040), (place.x, place.y, place.cx, place.cy));
    }

    // A message that keeps the size or the position is not a move to another monitor.
    [Theory]
    [InlineData(0x0001)]
    [InlineData(0x0002)]
    public void AMessageThatDoesNotPlaceTheDialogIsLeftAlone(uint flags)
    {
        var place = new MaximizedPlace.WINDOWPOS { x = 5, y = 6, cx = 7, cy = 8, flags = flags };

        Assert.False(MaximizedPlace.TakeWorkArea(ref place, 0, 0, 1920, 1040));

        Assert.Equal((5, 6, 7, 8), (place.x, place.y, place.cx, place.cy));
    }
}
