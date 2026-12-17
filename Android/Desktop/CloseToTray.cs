// Linux/Platform/CloseToTray.cs on a phone: there is no tray, so closing the main window always closes it.
using System.ComponentModel;

namespace KillerFamily.Shell;

internal sealed class CloseToTray
{
    internal const string SettingName = "CloseToTray";
    internal static bool Available => false;
    private readonly Avalonia.Controls.Control _window;
    private CloseToTray(Avalonia.Controls.Control window) => _window = window;
    internal static CloseToTray Attach(KillerFamily.Compat.Window window, string appName, Func<string, string> loc, Func<bool> isEnabled) => new(window);
    internal bool InTray => false;
    internal bool HideInstead(CancelEventArgs e) => false;
    internal void ShowWindow() { }
    internal void Exit() => (_window as KillerFamily.Compat.Window)?.Close();
}
