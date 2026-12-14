using Avalonia.Platform;

namespace KillerFamily.Shell;

/// <summary>
/// An app's icon in the desktop's tray, with an Open and an Exit row. It is made once and stays until the app ends:
/// Ubuntu's tray keeps showing an icon that was taken back, so a new one for each time the window goes away piles up.
/// When the app hides in the tray, and whether the desktop has one at all, is the app's own business.
/// </summary>
internal sealed class KeptTrayIcon(string appName, Uri picture, Action open, Action exit)
{
    private TrayIcon? _icon;

    /// <summary>Shows the icon, or puts new texts on the one that is there. False when the desktop took none.</summary>
    internal bool Show(string openText, string exitText)
    {
        try
        {
            if (_icon != null)
            {
                if (_icon.Menu is { Items: [NativeMenuItem first, NativeMenuItem last] }) (first.Header, last.Header) = (openText, exitText);   // the language can have changed
                return true;
            }
            NativeMenuItem openRow = new(openText), exitRow = new(exitText);
            openRow.Click += (_, _) => open();
            exitRow.Click += (_, _) => exit();
            using var file = AssetLoader.Open(picture);
            _icon = new TrayIcon { Icon = new WindowIcon(file), ToolTipText = appName, Menu = new NativeMenu { Items = { openRow, exitRow } } };
            _icon.Clicked += (_, _) => open();
            TrayIcon.SetIcons(Application.Current!, [_icon]);   // it reaches the desktop only as the application's own icon
            return true;
        }
        catch { Remove(); return false; }   // no session bus
    }

    /// <summary>For the end of the app only.</summary>
    internal void Remove()
    {
        var icon = _icon;
        _icon = null;
        if (icon == null) return;
        Application.Current?.ClearValue(TrayIcon.IconsProperty);
        icon.Dispose();
    }
}
