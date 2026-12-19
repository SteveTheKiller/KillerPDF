using System.Runtime.CompilerServices;

namespace KillerPDF;

internal static class Program
{
    /// <summary>#513: Shift was down when this process started.</summary>
    internal static bool StartedWithShift { get; private set; }

    // A per-user copy's open verb is a command line, which carries no key state, so a quick Shift+Enter in
    // Explorer has to be read before WPF loads. App is named only in RunApp, so nothing here loads it first.
    [STAThread]
    private static void Main()
    {
        StartedWithShift = Services.ShiftLaunch.ShiftHeld();
        RunApp();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RunApp() => App.Main();
}
