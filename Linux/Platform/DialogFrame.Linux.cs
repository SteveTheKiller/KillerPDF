// The part of the dialog frame that talks to the window system. The card itself is the shared Controls/DialogFrame.cs.
using System.Windows;
using Avalonia.Styling;

namespace KillerPDF;

internal static partial class DialogFrame
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Window, object> PaneCentered = new();
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Window, object> DeclaredMinimums = new();
    internal const double ResizeGrabInside = 4;

    internal static void KeepDeclaredMinimum(Window win) => DeclaredMinimums.AddOrUpdate(win, new object());

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Window, object> PageWindows = new();

    /// <summary>With two documents side by side, a dialog that fits opens over the one it belongs to, else over the window.
    /// One sized by its content still reports the largest size it may have here, so the content is measured.</summary>
    private static void CenterOnOwnerPane(Window win)
    {
        if (PageWindows.TryGetValue(win, out _) || win.WindowStartupLocation != WindowStartupLocation.CenterOwner) return;
        if (win.Owner is not KillerPDF.Shell.MainWindow main || win.Content is not Avalonia.Controls.Control content) return;
        content.Measure(new Size(double.IsNaN(win.Width) ? win.MaxWidth : win.Width, double.IsNaN(win.Height) ? win.MaxHeight : win.Height));
        Place(new(double.IsNaN(win.Width) ? Math.Max(content.DesiredSize.Width, win.MinWidth) : win.Width,
            double.IsNaN(win.Height) ? Math.Max(content.DesiredSize.Height, win.MinHeight) : win.Height));
        // Its text can still settle narrower in the first layout.
        if (win.SizeToContent != SizeToContent.Manual)
            Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (win.IsVisible) Place(win.Bounds.Size); }, Avalonia.Threading.DispatcherPriority.Loaded);

        void Place(Size size)
        {
            Rect area = main.ActivePaneScreenArea() is { } pane && KillerPDF.Controls.PageWindowSizing.FitsOnPane(pane, size) ? pane
                : new(main.Position.X / main.RenderScaling, main.Position.Y / main.RenderScaling, main.Bounds.Width, main.Bounds.Height);
            var corner = KillerPDF.Controls.PageWindowSizing.CenteredIn(area, size);
            win.Position = new PixelPoint((int)(corner.X * main.RenderScaling), (int)(corner.Y * main.RenderScaling));
            KeepOnScreen(win);
        }
    }

    /// <summary>Moves a window that has grown past the bottom of its screen back up, so its buttons stay in reach.</summary>
    internal static void KeepOnScreen(Window win)
    {
        if (win.Screens.ScreenFromWindow(win) is not { } screen) return;
        int over = win.Position.Y + (int)Math.Ceiling(win.Height * win.RenderScaling) - screen.WorkingArea.Bottom;
        if (over > 0) win.Position = win.Position.WithY(Math.Max(screen.WorkingArea.Y, win.Position.Y - over));
    }

    /// <summary>Lists in a dialog take the pane's colors, and their rows fill the width.</summary>
    private static void ListColors(Window win)
    {
        var lists = new Avalonia.Styling.Style(x => x.OfType<ListBox>());
        void Follow(AvaloniaProperty property, string key) => lists.Setters.Add(new Avalonia.Styling.Setter(property, new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension(key)));
        Follow(TemplatedControl.BackgroundProperty, "PaneBrush");
        Follow(TemplatedControl.ForegroundProperty, "TextBrush");
        Follow(TemplatedControl.BorderBrushProperty, "CardBorderBrush");
        win.Styles.Add(lists);
        // A list keeps Enter here. On Windows it goes past the list to the dialog's own button. An open dropdown's rows are
        // list rows too, and there Enter picks the row.
        win.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || e.Source is not (ListBoxItem or ListBox) or ComboBoxItem) return;
            if (Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(win).OfType<Avalonia.Controls.Button>().FirstOrDefault(b => b.IsDefault && b.IsEffectivelyEnabled && b.IsEffectivelyVisible) is not { } own) return;
            e.Handled = true;
            own.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        }, RoutingStrategies.Tunnel);
    }

    /// <summary>A window around a page preview: it opens as tall as its options, at the size it was last left at, shrinks until
    /// only a few options show, and stays centered on its owner.</summary>
    internal static void EnablePageSizing(Window win, string windowType, Avalonia.Controls.Control preview,
        double previewFloor = KillerPDF.Controls.PageWindowSizing.PreviewFloor, Func<double>? fittedExtraWidth = null)
    {
        KeepDeclaredMinimum(win);
        PageWindows.AddOrUpdate(win, new object());
        EnableEdgeResize(win);
        win.Opened += (_, _) =>
        {
            if (win.Content is not Avalonia.Controls.Control content) return;
            preview.IsVisible = false;
            content.InvalidateMeasure();
            content.Measure(Size.Infinity);
            // The options and one page beside them have to fit on the screen, or the app size gives way.
            double drawn = KillerFamily.Windowing.DialogScale.Drawn(win);
            double scale = KillerFamily.Windowing.DialogScale.FitWidth(win, KillerPDF.Controls.PageWindowSizing.Minimum(content.DesiredSize, previewFloor, drawn).Width);
            if (scale != drawn) { content.InvalidateMeasure(); content.Measure(Size.Infinity); }
            Size options = content.DesiredSize;
            double optionsHeight = (Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(content).OfType<ScrollViewer>()
                .FirstOrDefault(s => s.Name == KillerPDF.Controls.PageWindowLayout.OptionsScrollerName)?.DesiredSize.Height ?? 0) * scale;
            preview.IsVisible = true;
            Size min = KillerPDF.Controls.PageWindowSizing.Minimum(options, previewFloor, scale), room = new(SystemParameters.WorkArea.Width, SystemParameters.WorkArea.Height);
            double leastHeight = KillerPDF.Controls.PageWindowSizing.MinimumHeight(options.Height, optionsHeight, scale);
            win.SizeToContent = SizeToContent.Manual;
            win.MinWidth = Math.Min(min.Width, room.Width); win.MinHeight = Math.Min(leastHeight, room.Height);
            Size size = KeptSize(windowType) ?? min;
            if (KeptSize(windowType) == null && fittedExtraWidth != null)
            {
                content.InvalidateMeasure(); content.Measure(min); content.Arrange(new Rect(min));
                if (fittedExtraWidth() * scale is var extra && double.IsFinite(extra) && extra > 0) size = min.WithWidth(Math.Ceiling(min.Width + extra));
            }
            win.Width = Math.Clamp(size.Width, win.MinWidth, room.Width); win.Height = Math.Clamp(size.Height, win.MinHeight, room.Height);
            if (win.Owner is not Avalonia.Controls.Window owner) return;
            win.Position = owner.Position + new PixelVector((int)((owner.Bounds.Width - win.Width) / 2 * owner.RenderScaling), (int)((owner.Bounds.Height - win.Height) / 2 * owner.RenderScaling));
        };
        RememberSize(win, windowType);
    }

    private static Size? KeptSize(string windowType)
    {
        double[] kept = [.. (App.GetSetting(KillerPDF.Controls.PageWindowSizing.SettingKey(windowType, "Size")) ?? "").Split(',').Select(n => double.TryParse(n, System.Globalization.CultureInfo.InvariantCulture, out double v) ? v : 0)];
        return kept.Length == 2 && kept[0] > 0 && kept[1] > 0 ? new Size(kept[0], kept[1]) : null;
    }

    /// <summary>Keeps the size a window is closed at.</summary>
    internal static void RememberSize(Window win, string windowType) => win.Closing += (_, _) =>
    {
        // A height set while closing hasn't reached the bounds yet.
        double height = double.IsNaN(win.Height) ? win.Bounds.Height : win.Height;
        if (win.WindowState == WindowState.Normal) App.SetSetting(KillerPDF.Controls.PageWindowSizing.SettingKey(windowType, "Size"), string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{win.Bounds.Width:0},{height:0}"));
    };

    /// <summary>Gives a window the size it was last closed at, within its own minimum and the screen.</summary>
    internal static void RestoreSize(Window win, string windowType)
    {
        if (KeptSize(windowType) is not { } kept) return;
        win.Width = Math.Max(win.MinWidth, Math.Min(kept.Width, SystemParameters.WorkArea.Width));
        win.Height = Math.Max(win.MinHeight, Math.Min(kept.Height, SystemParameters.WorkArea.Height));
    }

    /// <summary>A drag on the shadow halo or just inside the card's edge resizes the window. It never gets smaller than it opened.</summary>
    internal static void EnableEdgeResize(Window win)
    {
        win.CanResize = true;
        WindowEdge? EdgeAt(Point at)
        {
            double band = Value(win, "DialogHaloMargin", new Thickness(8)).Left + ResizeGrabInside;
            bool left = at.X < band, right = at.X >= win.Bounds.Width - band, top = at.Y < band, bottom = at.Y >= win.Bounds.Height - band;
            return win.WindowState != WindowState.Normal ? null
                : top ? left ? WindowEdge.NorthWest : right ? WindowEdge.NorthEast : WindowEdge.North
                : bottom ? left ? WindowEdge.SouthWest : right ? WindowEdge.SouthEast : WindowEdge.South
                : left ? WindowEdge.West : right ? WindowEdge.East : null;
        }
        win.AddHandler(InputElement.PointerMovedEvent, (_, e) => win.Cursor = EdgeAt(e.GetPosition(win)) switch
        {
            WindowEdge.West or WindowEdge.East => Cursors.SizeWE,
            WindowEdge.North or WindowEdge.South => Cursors.SizeNS,
            WindowEdge.NorthWest or WindowEdge.SouthEast => Cursors.SizeNWSE,
            WindowEdge.NorthEast or WindowEdge.SouthWest => Cursors.SizeNESW,
            _ => null,
        }, RoutingStrategies.Tunnel);
        win.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            if (!e.GetCurrentPoint(win).Properties.IsLeftButtonPressed || EdgeAt(e.GetPosition(win)) is not { } edge) return;
            e.Handled = true;
            win.BeginResizeDrag(edge, e);
        }, RoutingStrategies.Tunnel);
        win.StateChanged += (_, _) =>
        {
            if (win.Content is not Avalonia.Controls.Control host) return;
            if (win.WindowState == WindowState.Maximized) host.Margin = default;
            else host.SetResourceReference(Avalonia.Layout.Layoutable.MarginProperty, "DialogHaloMargin");
        };
        win.Opened += (_, _) =>
        {
            if (DeclaredMinimums.TryGetValue(win, out _)) return;
            // One sized by its content still has the window system's own starting size here, and gets its real one in the first layout.
            if (win.SizeToContent == SizeToContent.Manual) Hold();
            else Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (win.IsVisible) Hold(); }, Avalonia.Threading.DispatcherPriority.Loaded);
        };
        void Hold()
        {
            win.MinWidth = Math.Max(win.MinWidth, Math.Min(win.Bounds.Width, SystemParameters.WorkArea.Width));
            win.MinHeight = Math.Max(win.MinHeight, Math.Min(win.Bounds.Height, SystemParameters.WorkArea.Height));
        }
    }
}
