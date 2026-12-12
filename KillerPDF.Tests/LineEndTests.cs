using System.Windows;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

// Issue 566: a Z is two level lines and a slanted one, so holding Shift switches Level for the line being drawn.
public sealed class LineEndTests
{
    [Theory]
    [InlineData(true, false, 90, 60, 90, 50)]    // Level: wider than tall, so horizontal
    [InlineData(true, false, 20, 95, 10, 95)]    // Level: taller than wide, so vertical
    [InlineData(true, true, 90, 60, 90, 60)]     // Shift lets a level line slant
    [InlineData(false, false, 90, 60, 90, 60)]   // Level off: any angle
    [InlineData(false, true, 90, 60, 90, 50)]    // Shift levels a free line
    public void ShiftSwitchesLevelWhileALineIsDrawn(bool level, bool shift, double x, double y, double endX, double endY)
        => Assert.Equal(new Point(endX, endY), LineEnd.At(new Point(10, 50), new Point(x, y), level, shift));
}
