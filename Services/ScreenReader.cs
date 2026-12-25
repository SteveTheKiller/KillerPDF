using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace KillerPDF.Services;

/// <summary>
/// Whether a screen reader is running. A listener for accessibility events is no sign of one: Windows itself listens from
/// the app's first menu, list or tooltip on, until the app closes, and other programs do too (#582).
/// </summary>
internal static class ScreenReader
{
    private const uint GetScreenReader = 0x0046;   // SPI_GETSCREENREADER

    /// <summary>
    /// Screen readers set Windows' flag for it. Microsoft documents that Narrator may not, so the name it holds while
    /// it runs counts too.
    /// </summary>
    public static bool IsRunning =>
        OperatingSystem.IsWindows() && (SystemParametersInfo(GetScreenReader, 0, out int on, 0) && on != 0 || Holds("NarratorRunning"));

    /// <summary>True while a program in this session holds the named mutex.</summary>
    internal static bool Holds(string name)
    {
        try
        {
            if (!Mutex.TryOpenExisting(name, out Mutex? held)) return false;
            held.Dispose();
            return true;
        }
        catch (UnauthorizedAccessException) { return true; }   // it exists, and belongs to a program with more rights
    }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action, uint size, out int value, uint update);
}
