// The window draws its own title bar and frame, made from the Windows window's XAML (wpf2ava.py). Here is what Windows does for that
// bar by itself: moving and sizing the window, and the card a right-click on the bar opens.
using Avalonia.Controls.Primitives.PopupPositioning;
using KillerPDF.Controls;
using KillerPDF.Services;

namespace KillerPDF.Shell;

public sealed partial class MainWindow
{
    private const double EdgeSize = 5, CornerSize = 14;
    private static readonly Thickness CardHalo = new(22, 18, 22, 26);   // MenuRoot's margin in the card's template
    private Grid _resizeEdges = null!;
    private int _armedCommand;

    private void StartTitleBar()
    {
        WindowDecorations = WindowDecorations.None;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Resources["ChromeCloseCorner"] = new CornerRadius(0);
        WireWindowFrame();
        RootBorder.ClipToBounds = true;   // to its round corners, which Windows cuts by itself
        TitleIcon.Source = AppIcon.Main;
        TitleBarBorder.PointerPressed += (_, e) => PressCaption(e);
        TitleBarBorder.PointerReleased += (_, e) =>
        {
            if (e.Handled || e.InitialPressMouseButton != Avalonia.Input.MouseButton.Right) return;
            e.Handled = true;
            ShowSystemMenu(e.GetPosition(this), keyboard: false);
        };
        ResizeGripDots.PointerEntered += (_, _) => ResizeGripDots.Cursor = LayoutDirection.GripCursor(FlowDirection);

        var over = (Grid)RootBorder.Child!;
        WireShortcutsSheet();
        WireAboutSheet();
        WireWhatsNewSheet();
        TouchScroll.Enable(WhatsNewScroller);
        over.Children.Add(ShortcutsOverlay);   // a long job's cover goes beside it, over the whole window
        over.Children.Add(AboutOverlay);
        over.Children.Add(WhatsNewOverlay);
        over.Children.Add(_resizeEdges = ResizeEdges());
        // The desktop only lets a window move or resize while a button is held, so the card's Move and Size take hold at the next press.
        AddHandler(PointerPressedEvent, RunArmedCommand, RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent, EndResizeByEdge, RoutingStrategies.Tunnel);
        ThemeManager.ThemeChanged += DrawWindowEdge;
        Closed += (_, _) => ThemeManager.ThemeChanged -= DrawWindowEdge;
        DrawWindowEdge();
    }

    /// <summary>A press on the bar, or on the empty part of the tab strip: drags the window, and a second one maximizes it.</summary>
    private void PressCaption(PointerPressedEventArgs e)
    {
        if (e.Handled || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        e.Handled = true;
        if (e.ClickCount == 2) MaximizeBtn_Click(this, e);
        else BeginMoveDrag(e);
    }
    private void LogoBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) { if (e.Pressed is { } press) PressCaption(press); }

    /// <summary>98SE's tab strip has a set height, which the strip's own scale does not reach.</summary>
    private void SizeTabBands()
    {
        foreach (var pane in Panes)
        {
            pane.TabStripBorderCtl.Resources.Remove("TabBandHeight");
            if (_appScale != 1 && pane.TabStripBorderCtl.TryFindResource("TabBandHeight") is double height and > 0)
                pane.TabStripBorderCtl.Resources["TabBandHeight"] = height * _appScale;
        }
    }

    private void ResizeGrip_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (WindowState != WindowState.Normal || e.Pressed is not { } press || !press.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        e.Handled = true;
        ResizeByEdge(FlowDirection == FlowDirection.RightToLeft ? WindowEdge.SouthWest : WindowEdge.SouthEast, press);
    }

    /// <summary>A thin strip along each side and corner that sizes the window, over everything else. It does not turn around in a
    /// right-to-left language, because the window's sides don't either.</summary>
    private Grid ResizeEdges()
    {
        var edges = new Grid { FlowDirection = FlowDirection.LeftToRight, ZIndex = 100000 };
        void Add(WindowEdge edge, StandardCursorType cursor, HorizontalAlignment across, VerticalAlignment down, double width, double height)
        {
            var strip = new Border { Background = Brushes.Transparent, Cursor = new Avalonia.Input.Cursor(cursor), HorizontalAlignment = across, VerticalAlignment = down, Width = width, Height = height };
            strip.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
                e.Handled = true;
                ResizeByEdge(edge, e);
            };
            edges.Children.Add(strip);
        }
        Add(WindowEdge.North, StandardCursorType.TopSide, HorizontalAlignment.Stretch, VerticalAlignment.Top, double.NaN, EdgeSize);
        Add(WindowEdge.South, StandardCursorType.BottomSide, HorizontalAlignment.Stretch, VerticalAlignment.Bottom, double.NaN, EdgeSize);
        Add(WindowEdge.West, StandardCursorType.LeftSide, HorizontalAlignment.Left, VerticalAlignment.Stretch, EdgeSize, double.NaN);
        Add(WindowEdge.East, StandardCursorType.RightSide, HorizontalAlignment.Right, VerticalAlignment.Stretch, EdgeSize, double.NaN);
        // A corner is two strips, so the close button and the footer keep all but their outer edge.
        foreach (var (edge, cursor, across, down) in new[]
        {
            (WindowEdge.NorthWest, StandardCursorType.TopLeftCorner, HorizontalAlignment.Left, VerticalAlignment.Top),
            (WindowEdge.NorthEast, StandardCursorType.TopRightCorner, HorizontalAlignment.Right, VerticalAlignment.Top),
            (WindowEdge.SouthWest, StandardCursorType.BottomLeftCorner, HorizontalAlignment.Left, VerticalAlignment.Bottom),
            (WindowEdge.SouthEast, StandardCursorType.BottomRightCorner, HorizontalAlignment.Right, VerticalAlignment.Bottom),
        })
        {
            Add(edge, cursor, across, down, CornerSize, EdgeSize);
            Add(edge, cursor, across, down, EdgeSize, CornerSize);
        }
        return edges;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ActualTransparencyLevelProperty && _resizeEdges is not null) DrawWindowEdge();
        if (change.Property == IsVisibleProperty) FollowDesktopOutOfFullScreen();   // it can have ended full screen just before the window hid
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (_resizeEdges is null || WindowState == WindowState.Minimized) return;
        FollowDesktopOutOfFullScreen();
        SetMaximizeGlyph(MaximizeBtn, WindowState == WindowState.Maximized ? "" : "");
        DrawWindowEdge();
    }

    /// <summary>A floating window has a 1px line around it, since the desktop draws none. One that fills the screen has none, and 98SE
    /// draws its own raised frame in both. Its corners are the theme's while it floats, and square on a desktop that cannot show what is
    /// behind them.</summary>
    private void DrawWindowEdge()
    {
        bool floating = !_fullScreen && WindowState != WindowState.Maximized;
        bool round = floating && (Check.Headless || ActualTransparencyLevel == WindowTransparencyLevel.Transparent);
        foreach (string corner in (string[])["WindowCornerRadius", "TitleBarCornerRadius"])
            if (round) _windowFrame.Resources.Remove(corner); else _windowFrame.Resources[corner] = new CornerRadius(0);
        if (round) Background = Brushes.Transparent; else this.SetResourceReference(BackgroundProperty, "BackgroundBrush");
        _windowFrame.Resources["RootBorderThickness"] = new Thickness(floating && ThemeManager.Current != KillerPDF.Services.Theme.SE98 ? 1 : 0);
        _resizeEdges.IsVisible = floating;
    }

    // ---- The window card ----
    private void ShowSystemMenu(Point at, bool keyboard)
    {
        if (_sysMenu is { IsOpen: true }) _sysMenu.IsOpen = false;
        SystemMenuOpening();
        var menu = _sysMenu = BuildSystemMenu(WindowState == WindowState.Maximized);
        menu.PlacementTarget = this;
        menu.Placement = Avalonia.Controls.PlacementMode.AnchorAndGravity;
        menu.PlacementAnchor = PopupAnchor.TopLeft;
        menu.PlacementGravity = PopupGravity.BottomRight;
        menu.PlacementRect = new Rect(at, new Size(1, 1));
        // The card's edge goes to the pointer, not its shadow's.
        menu.HorizontalOffset = -CardHalo.Left;
        menu.VerticalOffset = -CardHalo.Top;
        if (keyboard && _sysMenuTiles is { } tiles)
            menu.Opened += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (menu.IsOpen) FindTiles(tiles).FirstOrDefault(tile => tile.IsEnabled && tile.IsVisible && tile.Focusable)?.Focus();
            }, Avalonia.Threading.DispatcherPriority.Input);
        menu.IsOpen = true;
        Anim.FadeIn(menu);
    }

    private void SendSysCommand(int command)
    {
        switch (command)
        {
            case SC_MINIMIZE: WindowState = WindowState.Minimized; break;
            case SC_MAXIMIZE: WindowState = WindowState.Maximized; break;
            case SC_RESTORE: WindowState = WindowState.Normal; break;
            case SC_CLOSE: Close(); break;
            default: Arm(command); break;
        }
    }

    private void Arm(int command)
    {
        _armedCommand = command;
        if (command != 0) _beforeArmed = (Bounds.Width, Bounds.Height, Position);
        if (command == 0) ClearValue(CursorProperty);
        else Cursor = new Avalonia.Input.Cursor(command == SC_MOVE ? StandardCursorType.SizeAll : StandardCursorType.BottomRightCorner);
    }

    private void RunArmedCommand(object? sender, PointerPressedEventArgs e)
    {
        int command = _armedCommand;
        if (command == 0) return;
        Arm(0);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        e.Handled = true;
        if (command == SC_MOVE) { BeginMoveDrag(e); return; }
        // The nearest corner follows the pointer.
        var at = e.GetPosition(null);
        bool left = at.X < Bounds.Width / 2, top = at.Y < Bounds.Height / 2;
        ResizeByEdge(top ? left ? WindowEdge.NorthWest : WindowEdge.NorthEast : left ? WindowEdge.SouthWest : WindowEdge.SouthEast, e);
    }

    private (double Width, double Height, PixelPoint At) _beforeArmed;

    /// <summary>After the card's Move or Size, the arrow keys do it, one pixel at a time with Ctrl. Enter keeps it and Esc puts the
    /// window back. On Wayland a window can't place itself, so there Move needs the mouse.</summary>
    private bool ArmedKey(Key key, KeyModifiers held)
    {
        if (_armedCommand == 0) return false;
        if (key is Key.Enter or Key.Escape)
        {
            if (key == Key.Escape) (Width, Height, Position) = _beforeArmed;
            Arm(0);
            return true;
        }
        int step = held.HasFlag(KeyModifiers.Control) ? 1 : 10;
        int across = key == Key.Left ? -step : key == Key.Right ? step : 0, down = key == Key.Up ? -step : key == Key.Down ? step : 0;
        if (across == 0 && down == 0) return false;
        if (_armedCommand == SC_MOVE) Position += new PixelVector(across, down);
        else (Width, Height) = (Math.Max(MinWidth, Bounds.Width + across), Math.Max(MinHeight, Bounds.Height + down));
        return true;
    }

    /// <summary>Alt+Space opens the window card.</summary>
    private Action? WindowKey(KeyEventArgs e) => (e.KeyModifiers, e.Key) switch
    {
        (KeyModifiers.Alt, Key.Space) => () => ShowSystemMenu(new Point(FlowDirection == FlowDirection.RightToLeft ? Bounds.Width - 8 : 8, 36), keyboard: true),
        _ => null,
    };

    // ---- The Tools card's captions ----
    /// <summary>The width a caption needs on one line, in the card's own text.</summary>
    private static double CaptionWidth(ContextMenu menu, string text)
    {
        var probe = new Avalonia.Controls.TextBlock { Text = text, FontFamily = menu.FontFamily, FontSize = 11 };
        probe.Measure(Size.Infinity);
        return Math.Ceiling(probe.DesiredSize.Width);
    }

    /// <summary>Widens the card's columns to the longest piece that cannot be broken: a word, or the part of one up to a break its
    /// language lists, with the hyphen it gets there.</summary>
    private static void FitHyphenatedCaptions(ContextMenu menu, IEnumerable<string> captions)
    {
        double need = ToolsCaptionWidth;
        foreach (string word in captions.SelectMany(text => text.Split(' ')))
        {
            string[] pieces = word.Split(SoftHyphen);
            for (int i = 0; i < pieces.Length; i++) need = Math.Max(need, CaptionWidth(menu, i < pieces.Length - 1 ? pieces[i] + "-" : pieces[i]));
        }
        menu.MinWidth = menu.MaxWidth = (need + ToolsTileWidth - ToolsCaptionWidth) * ToolsColumns + Frame + Halo;
        menu.Resources["CardCaptionWidth"] = need;
        menu.Resources["CardCaptionWidthFor"] = menu.MaxWidth;
    }

    /// <summary>Breaks each word too long for its column where its language lists a break, and shows the hyphen.</summary>
    private static void BreakCaption(ContextMenu menu, TextBlock caption)
    {
        if (caption.Text is not { } text || !text.Contains(SoftHyphen) || menu.Resources["CardCaptionWidth"] is not double room) return;
        caption.Text = string.Join(" ", text.Split(' ').Select(word =>
            word.Replace(SoftHyphen.ToString(), CaptionWidth(menu, word.Replace(SoftHyphen.ToString(), "")) > room ? "-\n" : "")));
    }
    private const char SoftHyphen = (char)0xAD;
}
