// About above a dialog or a tool window (Shell/About.Extras.cs on Windows). The card moves into a window of its own over the one in
// front, centered on it, because a desktop may not let a window say where it opens. It goes back when About closes.
using KillerPDF.Controls;

namespace KillerPDF.Shell;

public sealed partial class MainWindow
{
    private Window? _aboutHost;

    /// <summary>F12, or whatever key About is moved to, pressed in a window that belongs to this one.</summary>
    static MainWindow() => KeyDownEvent.AddClassHandler<Avalonia.Controls.Window>((window, e) =>
    {
        if (window is MainWindow) return;
        MainWindow? main = null;
        for (var owner = window.Owner; owner is Avalonia.Controls.Window next; owner = next.Owner)
            if (owner is MainWindow found) { main = found; break; }
        if (main is null) return;
        var (key, _, _, swallow) = main.TranslateShortcut(e.Key, e.KeyModifiers, Key.None);
        if (swallow || key != Key.F12 && !(key == Key.Escape && window == main._aboutHost)) return;
        e.Handled = true;
        if (window == main._aboutHost) main.CloseAboutOverlay(); else main.ShowAboutOverlay();
    }, RoutingStrategies.Tunnel);

    /// <summary>The window About opens above: the active one that belongs to this window, or else the newest.</summary>
    private Avalonia.Controls.Window? AboutFrontWindow()
    {
        var below = new List<Avalonia.Controls.Window>();
        void Gather(Avalonia.Controls.Window window) { foreach (var owned in window.OwnedWindows.Where(w => w.IsVisible)) { below.Add(owned); Gather(owned); } }
        Gather(this);
        return below.LastOrDefault(w => w.IsActive) ?? below.LastOrDefault();
    }

    private void HostAboutAbove(Avalonia.Controls.Window front)
    {
        if (_aboutHost is not null || AboutOverlay.Parent is not Avalonia.Controls.Panel home) return;
        int place = home.Children.IndexOf(AboutOverlay);
        home.Children.Remove(AboutOverlay);
        var dim = AboutOverlay.Background;
        (AboutOverlay.Background, AboutOverlay.Margin) = (Brushes.Transparent, new Thickness(26));   // room for the card's shadow
        var host = new Window
        {
            Title = Title, WindowDecorations = Avalonia.Controls.WindowDecorations.None, Background = Brushes.Transparent, TransparencyLevelHint = [WindowTransparencyLevel.Transparent],
            CanResize = false, ShowInTaskbar = false, SizeToContent = SizeToContent.WidthAndHeight, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            FlowDirection = FlowDirection, FontFamily = FontFamily, Content = AboutOverlay,
        };
        host.Resources.MergedDictionaries.Add(new Borrowed(this));   // the card's styles and brushes
        host.Closed += (_, _) =>
        {
            host.Content = null;
            (AboutOverlay.Background, AboutOverlay.Margin) = (dim, default);
            home.Children.Insert(Math.Min(place, home.Children.Count), AboutOverlay);
            AboutOverlay.IsVisible = false;
            _aboutHost = null;
            if (front.IsVisible) front.Activate();
        };
        _aboutHost = host;
        _ = host.ShowDialog(front);
        // A desktop that cannot show through a window would put a black frame there.
        if (host.ActualTransparencyLevel == WindowTransparencyLevel.None) AboutOverlay.Margin = default;
    }

    /// <summary>Another window's resources, which can only belong to that window.</summary>
    private sealed class Borrowed(MainWindow from) : Avalonia.Controls.ResourceProvider
    {
        public override bool HasResources => true;
        public override bool TryGetResource(object key, Avalonia.Styling.ThemeVariant? theme, out object? value) => from.Resources.TryGetResource(key, theme, out value);
    }
}
