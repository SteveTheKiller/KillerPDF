#if SINGLEVIEW
// A phone has one view and no windows. Each window of the app becomes a layer over that view: the main window is the
// first, and every dialog or page window opened after it covers the ones below until it closes. The app's own code
// keeps calling Show, ShowDialog and Close as it does on the desktop.
using System.ComponentModel;
using Avalonia.Controls.Platform;
using Avalonia.Controls.Primitives;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Input.Platform;

namespace KillerFamily.Compat;

/// <summary>The one view, with the windows stacked in it. The platform puts Root on screen.</summary>
public static class ViewHost
{
    /// <summary>The view's content: the open windows, the last one on top.</summary>
    public static Panel Root { get; } = KeptClear(new() { Background = null });

    // The phone's own bars and cutouts sit over the view's edges, so the windows keep out of them.
    private static Panel KeptClear(Panel root)
    {
        root.AttachedToVisualTree += (_, _) =>
        {
            if (TopLevel.GetTopLevel(root)?.InsetsManager is not { } insets) return;
            // While the bars change, Avalonia reports them in screen pixels for a moment and then settles on the view's units
            // without saying so again, so they are read again once the layout has run.
            void Fit() { if (root.Margin != insets.SafeAreaPadding) root.Margin = insets.SafeAreaPadding; }
            Fit();
            insets.SafeAreaChanged += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(Fit, Avalonia.Threading.DispatcherPriority.Background);
            root.LayoutUpdated += (_, _) => Fit();
        };
        return root;
    }

    /// <summary>The windows that are open, oldest first.</summary>
    public static IReadOnlyList<ViewWindow> Open => [.. Root.Children.OfType<ViewWindow>()];

    /// <summary>The window that takes the input: the top one that is showing.</summary>
    public static ViewWindow? Top => Root.Children.OfType<ViewWindow>().LastOrDefault(w => w.IsVisible);

    /// <summary>What the platform's Back key does: it closes the window on top, and leaves the main window to the app.</summary>
    public static bool Back()
    {
        if (Top is not { } top || top == Root.Children.OfType<ViewWindow>().FirstOrDefault()) return false;
        top.Close();
        return true;
    }

    /// <summary>Holds up the caller while the condition is true, with the app still running: a modal dialog's wait.
    /// A platform whose dispatcher cannot run a nested loop, as on Android, puts its own wait here.</summary>
    public static Action<Func<bool>> WaitWhile { get; set; } = waiting =>
    {
        var frame = new Avalonia.Threading.DispatcherFrame();
        void Check() { if (waiting()) Avalonia.Threading.DispatcherTimer.RunOnce(Check, TimeSpan.FromMilliseconds(16)); else frame.Continue = false; }
        Check();
        Avalonia.Threading.Dispatcher.UIThread.PushFrame(frame);
    };

    /// <summary>The view's size changed, as when the phone turns: every window fills it again.</summary>
    internal static void Restack()
    {
        var top = Top;
        foreach (var window in Root.Children.OfType<ViewWindow>())
        {
            // Only the top window takes input; the ones it covers wait, as they do behind a dialog on the desktop.
            window.IsHitTestVisible = window == top;
            window.SetActive(window == top);
        }
    }
}

/// <summary>The screens as a layer sees them: none of its own.</summary>
public sealed class ViewScreens
{
    public Screen? Primary => null;
    public IReadOnlyList<Screen> All => [];
    public Screen? ScreenFromWindow(object window) => null;
    public Screen? ScreenFromVisual(Visual visual) => null;
}

/// <summary>A window as a layer of the one view. It keeps the members of a desktop window that the app uses; the ones
/// about a screen position or a frame are kept and not acted on, because a layer always fills the view.</summary>
public class ViewWindow : ContentControl
{
    protected override Type StyleKeyOverride => typeof(ContentControl);

    static ViewWindow()
    {
        // A layer always fills the view, whatever size the desktop window asked for.
        WidthProperty.OverrideMetadata<ViewWindow>(new StyledPropertyMetadata<double>(double.NaN, coerce: (_, _) => double.NaN));
        HeightProperty.OverrideMetadata<ViewWindow>(new StyledPropertyMetadata<double>(double.NaN, coerce: (_, _) => double.NaN));
        MinWidthProperty.OverrideMetadata<ViewWindow>(new StyledPropertyMetadata<double>(0, coerce: (_, _) => 0));
        MinHeightProperty.OverrideMetadata<ViewWindow>(new StyledPropertyMetadata<double>(0, coerce: (_, _) => 0));
        MaxWidthProperty.OverrideMetadata<ViewWindow>(new StyledPropertyMetadata<double>(double.PositiveInfinity, coerce: (_, _) => double.PositiveInfinity));
        MaxHeightProperty.OverrideMetadata<ViewWindow>(new StyledPropertyMetadata<double>(double.PositiveInfinity, coerce: (_, _) => double.PositiveInfinity));
        HorizontalAlignmentProperty.OverrideMetadata<ViewWindow>(new StyledPropertyMetadata<Avalonia.Layout.HorizontalAlignment>(Avalonia.Layout.HorizontalAlignment.Stretch, coerce: (_, _) => Avalonia.Layout.HorizontalAlignment.Stretch));
        VerticalAlignmentProperty.OverrideMetadata<ViewWindow>(new StyledPropertyMetadata<Avalonia.Layout.VerticalAlignment>(Avalonia.Layout.VerticalAlignment.Stretch, coerce: (_, _) => Avalonia.Layout.VerticalAlignment.Stretch));
    }

    public ViewWindow()
    {
        IsVisible = false;
        ViewHost.Root.PropertyChanged += (_, e) => { if (e.Property == BoundsProperty && IsVisible) FitChanged(); };
    }

    // ---- What a window is asked to be. ----
    public static readonly StyledProperty<string?> TitleProperty = AvaloniaProperty.Register<ViewWindow, string?>(nameof(Title));
    public string? Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public static readonly StyledProperty<WindowState> WindowStateProperty = AvaloniaProperty.Register<ViewWindow, WindowState>(nameof(WindowState));
    public WindowState WindowState { get => GetValue(WindowStateProperty); set => SetValue(WindowStateProperty, value); }
    public WindowStartupLocation WindowStartupLocation { get; set; }
    public SizeToContent SizeToContent { get; set; }
    public WindowDecorations WindowDecorations { get; set; } = WindowDecorations.Full;
    public IReadOnlyList<WindowTransparencyLevel> TransparencyLevelHint { get; set; } = [];
    public bool CanResize { get; set; } = true;
    public bool CanMinimize { get; set; } = true;
    public bool CanMaximize { get; set; } = true;
    public bool Topmost { get; set; }
    public bool ShowInTaskbar { get; set; }
    public bool ShowActivated { get; set; } = true;
    public WindowIcon? Icon { get; set; }
    public PixelPoint Position { get; set; }
    public bool ExtendClientAreaToDecorationsHint { get; set; }
    public double ExtendClientAreaTitleBarHeightHint { get; set; }
    public ViewWindow? Owner { get; set; }
    public IReadOnlyList<ViewWindow> OwnedWindows => [.. ViewHost.Open.Where(w => w.Owner == this)];

    // ---- What a window tells about the view it is in. ----
    private TopLevel? View => TopLevel.GetTopLevel(ViewHost.Root);
    public double RenderScaling => View?.RenderScaling ?? 1;
    public Size ClientSize => Bounds.Size;
    public Size? FrameSize => Bounds.Size;
    public IClipboard? Clipboard => View?.Clipboard;
    public IStorageProvider StorageProvider => View?.StorageProvider ?? throw new InvalidOperationException("The view is not on screen yet.");
    public IFocusManager? FocusManager => View?.FocusManager;
    public IInsetsManager? InsetsManager => View?.InsetsManager;
    /// <summary>A layer is on no screen of its own: the code that places a window by its screen leaves it where it is.</summary>
    public ViewScreens Screens { get; } = new();
    public event EventHandler? ScalingChanged;
    public event EventHandler<PixelPointEventArgs>? PositionChanged;
    // A layer is drawn by the app over its own view, so nothing behind it shows through.
    public static readonly DirectProperty<ViewWindow, WindowTransparencyLevel> ActualTransparencyLevelProperty =
        AvaloniaProperty.RegisterDirect<ViewWindow, WindowTransparencyLevel>(nameof(ActualTransparencyLevel), w => w.ActualTransparencyLevel);
    public WindowTransparencyLevel ActualTransparencyLevel => WindowTransparencyLevel.None;
    public void RequestAnimationFrame(Action<TimeSpan> action) => View?.RequestAnimationFrame(action);

    // ---- Open, on top, and closed. ----
    public bool IsActive { get; private set; }
    public event EventHandler? Activated;
    public event EventHandler? Deactivated;
    public event EventHandler? Opened;
    public event EventHandler? Closed;
    public event EventHandler<WindowClosingEventArgs>? Closing;
    internal void SetActive(bool on)
    {
        if (IsActive == on) return;
        IsActive = on;
        (on ? Activated : Deactivated)?.Invoke(this, EventArgs.Empty);
    }

    private bool _shown, _closed;
    private object? _result;
    private TaskCompletionSource<object?>? _waiting;

    public void Show()
    {
        if (_closed) throw new InvalidOperationException("A closed window cannot be shown again.");
        if (!ViewHost.Root.Children.Contains(this)) ViewHost.Root.Children.Add(this);
        IsVisible = true;
        ViewHost.Restack();
        if (_shown) return;
        _shown = true;
        // As on the desktop: the window is laid out and on screen when Opened comes.
        Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (!_closed) { OnOpened(EventArgs.Empty); Opened?.Invoke(this, EventArgs.Empty); } }, Avalonia.Threading.DispatcherPriority.Loaded);
    }

    public Task ShowDialog(ViewWindow owner) => ShowDialog<object?>(owner);
    public Task<T> ShowDialog<T>(ViewWindow owner)
    {
        Owner ??= owner;
        _waiting = new();
        Show();
        return _waiting.Task.ContinueWith(t => t.Result is T value ? value : default!, TaskScheduler.FromCurrentSynchronizationContext());
    }

    public void Hide()
    {
        IsVisible = false;
        ViewHost.Restack();
    }

    public void Activate()
    {
        if (!ViewHost.Root.Children.Contains(this)) return;
        // To the top of the stack, as a window brought forward on the desktop.
        ViewHost.Root.Children.Remove(this);
        ViewHost.Root.Children.Add(this);
        ViewHost.Restack();
    }

    public void Close() => Close(null);
    public void Close(object? dialogResult)
    {
        if (_closed) return;
        var asking = ClosingArgs();
        OnClosing(asking);
        Closing?.Invoke(this, asking);
        if (asking.Cancel) return;
        _closed = true;
        _result = dialogResult;
        // The windows it owns go with it, as on the desktop.
        foreach (var owned in OwnedWindows) owned.Close();
        ViewHost.Root.Children.Remove(this);
        ViewHost.Restack();
        OnClosed(EventArgs.Empty);
        Closed?.Invoke(this, EventArgs.Empty);
        _waiting?.TrySetResult(_result);
    }

    // Avalonia makes these itself and keeps the constructor to itself; the app's closing code takes no other kind.
    [System.Diagnostics.CodeAnalysis.DynamicDependency(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.NonPublicConstructors, typeof(WindowClosingEventArgs))]
    private static WindowClosingEventArgs ClosingArgs() => (WindowClosingEventArgs)Activator.CreateInstance(typeof(WindowClosingEventArgs),
        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, null, [WindowCloseReason.WindowClosing, true], null)!;

    protected virtual void OnOpened(EventArgs e) { }
    protected virtual void OnClosed(EventArgs e) { }
    protected virtual void OnClosing(WindowClosingEventArgs e) { }

    // A layer cannot be dragged or sized by hand: it fills the view.
    public void BeginMoveDrag(PointerPressedEventArgs e) { }
    public void BeginResizeDrag(WindowEdge edge, PointerPressedEventArgs e) { }

    private void FitChanged() => ScalingChanged?.Invoke(this, EventArgs.Empty);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        // Escape closes a dialog, as the desktop's dialogs do; the main window stays.
        if (!e.Handled && e.Key == Key.Escape && ViewHost.Open.FirstOrDefault() != this) { e.Handled = true; Close(); }
    }
}
#endif
