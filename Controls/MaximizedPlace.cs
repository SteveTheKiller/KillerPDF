using System;
using System.Runtime.InteropServices;

namespace KillerPDF.Controls
{
    /// <summary>
    /// Where a maximized dialog goes when Windows moves it, for DialogFrame. Win+Shift+an arrow brings the size of the
    /// monitor it came from, so it takes the work area of the monitor it lands on.
    /// </summary>
    internal static class MaximizedPlace
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct WINDOWPOS
        {
            public IntPtr hwnd, hwndInsertAfter;
            public int x, y, cx, cy;
            public uint flags;
        }

        /// <summary>False, with nothing changed, for a message that keeps the size or the position.</summary>
        internal static bool TakeWorkArea(ref WINDOWPOS place, int left, int top, int right, int bottom)
        {
            const uint noSize = 0x0001, noMove = 0x0002;
            if ((place.flags & (noSize | noMove)) != 0) return false;
            place.x = left;
            place.y = top;
            place.cx = right - left;
            place.cy = bottom - top;
            return true;
        }
    }
}
