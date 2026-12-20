using Avalonia.Platform;

namespace KillerFamily.Shell;

/// <summary>
/// An app's icon in the desktop's tray, with an Open and an Exit row and the app's own rows between them. It is made once and stays until the app ends:
/// Ubuntu's tray keeps showing an icon that was taken back, so a new one for each time the window goes away piles up.
/// When the app hides in the tray, and whether the desktop has one at all, is the app's own business.
/// </summary>
/// <param name="enabled">Whether the app's own row with this index can be used now. A row that can't keeps its place, dimmed.</param>
internal sealed class KeptTrayIcon(string appName, Uri picture, Action open, Action exit, IReadOnlyList<(Func<string> Text, Action Run)>? rows = null,
    Func<int, bool>? enabled = null)
{
    private TrayIcon? _icon;
    private readonly IReadOnlyList<(Func<string> Text, Action Run)> _rows = rows ?? [];

    private bool Usable(int item) => item == 0 || item > _rows.Count || enabled?.Invoke(item - 1) != false;

    /// <summary>Shows the icon, or brings the rows of the one that is there up to date. False when the desktop took none.</summary>
    internal bool Show(string openText, string exitText)
    {
        try
        {
            string[] texts = [openText, .. _rows.Select(r => r.Text()), exitText];
            if (_icon != null)
            {
                if (_icon.Menu is { } shown)
                    foreach (var (i, row) in shown.Items.OfType<NativeMenuItem>().Index())
                    {
                        row.Header = texts[i];   // the language can have changed
                        row.IsEnabled = Usable(i);
                    }
                return true;
            }
            Action[] runs = [open, .. _rows.Select(r => r.Run), exit];
            var menu = new NativeMenu();
            foreach (var (text, run) in texts.Zip(runs))
            {
                var row = new NativeMenuItem(text) { IsEnabled = Usable(menu.Items.Count) };
                row.Click += (_, _) => run();
                menu.Items.Add(row);
            }
            using var file = AssetLoader.Open(picture);
            _icon = new TrayIcon { Icon = new WindowIcon(file), ToolTipText = appName, Menu = menu };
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
