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

    /// <summary>One pane for now, so the toolkit's own centering on the owner is the right place.</summary>
    private static void CenterOnOwnerPane(Window win) { }

    /// <summary>Lists in a dialog take the pane's colors, and their rows fill the width.</summary>
    private static void ListColors(Window win)
    {
        var lists = new Avalonia.Styling.Style(x => x.OfType<ListBox>());
        void Follow(AvaloniaProperty property, string key) => lists.Setters.Add(new Avalonia.Styling.Setter(property, new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension(key)));
        Follow(TemplatedControl.BackgroundProperty, "PaneBrush");
        Follow(TemplatedControl.ForegroundProperty, "TextBrush");
        Follow(TemplatedControl.BorderBrushProperty, "CardBorderBrush");
        win.Styles.Add(lists);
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
            win.MinWidth = Math.Max(win.MinWidth, Math.Min(win.Bounds.Width, SystemParameters.WorkArea.Width));
            win.MinHeight = Math.Max(win.MinHeight, Math.Min(win.Bounds.Height, SystemParameters.WorkArea.Height));
        };
    }
}
