using System;
using System.Windows;

namespace KillerPDF.Services;

/// <summary>Where a line drawn with the Line tool ends while the pointer drags it.</summary>
internal static class LineEnd
{
    /// <summary>The end point: on the nearest axis when Level is on, at the pointer when it is off.
    /// Holding Shift switches Level for as long as it is down.</summary>
    internal static Point At(Point start, Point pointer, bool level, bool shiftHeld)
    {
        if (level == shiftHeld) return pointer;
        return Math.Abs(pointer.X - start.X) >= Math.Abs(pointer.Y - start.Y)
            ? new Point(pointer.X, start.Y)    // horizontal
            : new Point(start.X, pointer.Y);   // vertical
    }
}
