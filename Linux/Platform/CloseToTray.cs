// Shell/CloseToTray.cs for Linux. The icon is a StatusNotifierItem, which the toolkit draws. Not every desktop shows those, so a window
// only hides while one does, and comes back when the tray goes away under it.
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using Tmds.DBus.Protocol;

namespace KillerFamily.Shell;

// The kit's half (Kit/Later.cs) holds the setting's name and a HideInstead for apps without a tray, which this app never calls.
internal sealed partial class CloseToTray
{
    private const string Watcher = "org.kde.StatusNotifierWatcher";
    private static readonly List<CloseToTray> Open = [];
    private static bool _watching;

    private readonly Window _window;
    private readonly string _appName;
    private readonly Func<string, string> _loc;
    private readonly Func<bool> _isEnabled;
    private static KeptTrayIcon? _icon;   // one for all windows
    private bool _exitRequested;
    private WindowState _before;   // the window's state when it was last not minimized
    private Rect? _normalPlace;   // where a window that hid while it was maximized or in full screen goes back to once it is normal again

    /// <summary>Whether this desktop shows icons from apps.</summary>
    internal static bool Available { get; private set; }

    internal static CloseToTray Attach(Window window, string appName, Func<string, string> loc, Func<bool> isEnabled) => new(window, appName, loc, isEnabled);

    private CloseToTray(Window window, string appName, Func<string, string> loc, Func<bool> isEnabled)
    {
        (_window, _appName, _loc, _isEnabled) = (window, appName, loc, isEnabled);
        Open.Add(this);
        window.Closed += WindowClosed;
        if (window.WindowState != WindowState.Minimized) _before = window.WindowState;
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property != Window.WindowStateProperty || window.WindowState == WindowState.Minimized) return;
            if (window.WindowState == WindowState.Normal) TakeNormalPlace();
            if (_normalPlace == null || window.IsVisible) _before = window.WindowState;   // what a hidden window is told is not what it was
        };
        // A prompt that was turned down leaves the window open, and what the user does next ends the exit: the next close hides again.
        window.AddHandler(Avalonia.Input.InputElement.PointerPressedEvent, (_, _) => _exitRequested = false, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        window.AddHandler(Avalonia.Input.InputElement.KeyDownEvent, (_, _) => _exitRequested = false, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        if (_watching) return;
        _watching = true;
        _ = Task.Run(Watch);
    }

    /// <summary>Asks whether a tray is there, and hears of it coming and going.</summary>
    private static async Task Watch()
    {
        try
        {
            if (DBusAddress.Session is not { } address) return;
            var bus = new DBusConnection(address);   // for as long as the app runs
            await bus.ConnectAsync();
            await bus.AddMatchAsync(
                new MatchRule { Type = MessageType.Signal, Sender = "org.freedesktop.DBus", Interface = "org.freedesktop.DBus", Member = "NameOwnerChanged", Arg0 = Watcher },
                static (Message message, object? _) =>
                {
                    var reader = message.GetBodyReader();
                    reader.ReadString(); reader.ReadString();
                    return reader.ReadString().Length > 0;
                },
                static (Notification<bool> change) => { if (change.HasValue) Dispatcher.UIThread.Post(() => Changed(change.Value)); },
                emitOnCapturedContext: false);
            bool there = await bus.CallMethodAsync(Ask(bus), static (Message message, object? _) => message.GetBodyReader().ReadBool());
            Dispatcher.UIThread.Post(() => Changed(there));
        }
        catch (Exception e) when (e is DBusExceptionBase or IOException or System.Net.Sockets.SocketException or InvalidOperationException) { System.Diagnostics.Trace.WriteLine(e.Message); }

        static MessageBuffer Ask(DBusConnection bus)
        {
            using var writer = bus.GetMessageWriter();
            writer.WriteMethodCallHeader("org.freedesktop.DBus", "/org/freedesktop/DBus", "org.freedesktop.DBus", "NameHasOwner", "s");
            writer.WriteString(Watcher);
            return writer.CreateMessage();
        }
    }

    internal static void Changed(bool available)
    {
        Available = available;
        if (available) return;
        // A desktop shell that restarts is back in a moment, and the toolkit puts the icon back with it.
        DispatcherTimer.RunOnce(() => { if (!Available) foreach (var tray in Open.Where(t => t.InTray).ToList()) tray.ShowWindow(); }, TimeSpan.FromSeconds(5));
    }

    /// <summary>True while the window is hidden and its icon stands for it.</summary>
    internal bool InTray => _icon != null && !_window.IsVisible;

    /// <summary>Call first when the window closes. With the option on and a tray to go to, cancels the close, hides the window and
    /// returns true. Without a tray the window closes, because it could never be reached again.</summary>
    internal bool HideToTray(CancelEventArgs e)
    {
        if (_exitRequested || e.Cancel || !Available || !_isEnabled()) return false;
        if (e is WindowClosingEventArgs { CloseReason: WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown }) return false;
        if (!ShowIcon()) return false;
        e.Cancel = true;
        Hide();
        return true;
    }

    internal void Hide()
    {
        _normalPlace = _before == WindowState.Normal ? null : _normalPlace ?? _window.RestoreBounds;
        _window.Hide();
    }

    /// <summary>The window's state, or the one it comes back in.</summary>
    internal WindowState State => _normalPlace != null ? _before : _window.WindowState;

    /// <summary>The state it had when it was last not minimized.</summary>
    internal WindowState ShownState => _before;

    /// <summary>Where the window goes when it is normal again.</summary>
    internal Rect NormalPlace => _normalPlace ?? _window.RestoreBounds;

    /// <summary>Puts the window in its normal place, which the desktop no longer knows once it was hidden. It moves while it is
    /// hidden, and gets its size back when it stops being maximized or in full screen.</summary>
    private void TakeNormalPlace()
    {
        if (_normalPlace is not { } normal) return;
        if (!_window.IsVisible) { _window.Position = new((int)normal.X, (int)normal.Y); return; }
        _normalPlace = null;
        (_window.Width, _window.Height) = (normal.Width, normal.Height);
    }

    /// <summary>Brings the window back from the tray, the taskbar or behind other windows.</summary>
    /// <remarks>The desktop restores a minimized window by itself when it is activated, with the size it had. Told "normal"
    /// first, it would drop the maximizing. One that came out of the tray, or that a desktop won't restore, the app restores.</remarks>
    internal void ShowWindow()
    {
        bool away = !_window.IsVisible;
        if (away)
        {
            // The desktop forgets that the window was maximized or in full screen as it hides, and reads it again as it appears. The
            // window keeps the size it hid with: one that asks for its normal size just then is drawn smaller than the desktop makes it.
            if (_normalPlace != null) _window.WindowState = _before;
            _window.Show();
            Restore();
        }
        _window.Activate();
        if (_window.WindowState == WindowState.Minimized) DispatcherTimer.RunOnce(() => { if (_window.IsVisible) Restore(); }, TimeSpan.FromSeconds(0.5));
    }

    private void Restore() { if (_window.WindowState == WindowState.Minimized) _window.WindowState = _before; }

    /// <summary>Quits without hiding to the tray. The window comes back and closes the normal way, so its prompts run and can cancel,
    /// and the app's other windows follow it one at a time.</summary>
    internal void Exit()
    {
        ShowWindow();
        Restore();   // now, not when the desktop gets to it: a question over a minimized window is never seen
        _exitRequested = true;
        _window.Close();
    }

    private void WindowClosed(object? sender, EventArgs e)
    {
        Open.Remove(this);
        if (Open.Count == 0) { _icon?.Remove(); _icon = null; }
        else if (_exitRequested) Open[0].Exit();
    }

    /// <summary>False when the desktop took no icon.</summary>
    private bool ShowIcon()
    {
        _icon ??= new KeptTrayIcon(_appName, new Uri("avares://KillerPDF/Resources/kp-icon.png"), ShowAll, () => { if (Open.Count > 0) Open[0].Exit(); },
            openGlyph: "\uE8A7", exitGlyph: "\uE7E8");   // the ones on the Windows card's tiles
        return _icon.Show(string.Format(_loc("Str_Tray_Open"), _appName), _loc("Str_Tray_Exit"));
    }

    /// <summary>The icon stands for every window that is in the tray. With none there it brings the app to the front.</summary>
    private static void ShowAll()
    {
        var hidden = Open.Where(tray => tray.InTray).ToList();
        foreach (var tray in hidden.Count > 0 ? hidden : Open.TakeLast(1)) tray.ShowWindow();
    }
}
