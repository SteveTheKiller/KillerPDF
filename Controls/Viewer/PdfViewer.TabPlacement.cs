using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace KillerPDF.Controls;

public partial class PdfViewer
{
    private static readonly Transform BottomTabTransform = (Transform)new ScaleTransform(1, -1).GetAsFrozen();
    private static readonly string[] TabPlacementMargins =
    [
        "TabMargin", "TabActiveMargin", "TabInactiveFirstMargin", "TabInactiveLastMargin",
        "TabActiveFirstMargin", "TabActiveLastMargin", "TabActiveOnlyMargin"
    ];

    internal bool TabsAtBottom { get; private set; }
    internal Button NewTabButtonCtl => NewTabBtn;

    internal void SetTabPlacement(bool bottom)
    {
        TabsAtBottom = bottom;
        Grid.SetRow(TabStripBorder, bottom ? 2 : 0);
        RebuildTabStrip();
    }

    private void NewTab_Click(object sender, RoutedEventArgs e) => Host?.NewDocumentTab(this);

    // The blank band and its buttons open the tab placement card: the same two tiles the tab card carries, on the
    // family card (Steve 2026-11-27: the old text rows read as the stock menu). A tab's own right-click is handled
    // by Tab_RightClick and never reaches the band.
    private void TabStrip_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        e.Handled = true;
        if (Host is not { } host) return;
        var menu = MakeThemedMenu();
        host.FillCardMenu(menu, 3, TabPlacementTiles());
        // From the keyboard (Shift+F10 or the menu key) there is no pointer, so the card opens under what has focus.
        bool keyboard = e.CursorLeft < 0 || e.CursorTop < 0;
        menu.PlacementTarget = keyboard && e.OriginalSource is UIElement source ? source : TabStripBorder;
        menu.Placement = keyboard ? System.Windows.Controls.Primitives.PlacementMode.Bottom
            : System.Windows.Controls.Primitives.PlacementMode.MousePoint;
        menu.IsOpen = true;
    }

    private Features.ViewerCardTile[] TabPlacementTiles() =>
    [
        new(GlyphText(0xE70E), Loc("Str_Layout_TabsTop"), "AltShift:Up", () => Host?.SetTabPlacement(false), true)
            { Checked = !TabsAtBottom },
        new(GlyphText(0xE70D), Loc("Str_Layout_TabsBottom"), "AltShift:Down", () => Host?.SetTabPlacement(true), true)
            { Checked = TabsAtBottom },
    ];

    // At app size the strip scales and the page does not, so the active tab's foot ends on a
    // part-covered device row. The page's stroke tucked one unit under it showed through that row
    // as a line across the foot. Off 100% the page tucks one stroke further, so the tab's own
    // fill covers the stroke and the row under the foot is the page's ink, as KillerShell does.
    // Windows scaling lands the foot on the same part-covered row (a 4K monitor at 150%), so the test is the real
    // device scale, app size times Windows scaling, checked again on Loaded and when the window changes monitor
    // (Steve 2026-11-28).
    private double _appScale = 1;
    private bool _appScaled;

    internal void SetAppScale(double scale)
    {
        _appScale = scale;
        Resources["TabNameRounding"] = scale == 1;   // 98SE's tab names, see PdfViewer.xaml
        RefreshTabTuck();
    }

    private void RefreshTabTuck()
    {
        bool scaled = Math.Abs(_appScale * VisualTreeHelper.GetDpi(this).DpiScaleY - 1) > 0.001;
        if (_appScaled == scaled) return;
        _appScaled = scaled;
        ApplyTabPlacementChrome(TabStripBorder.Visibility == Visibility.Visible);
    }

    private void ApplyTabPlacementChrome(bool show)
    {
        bool bottom = TabsAtBottom && show;
        Transform tabTransform = bottom ? BottomTabTransform : Transform.Identity;
        if (!ReferenceEquals(TabStripBorder.Resources["TabPlacementTransform"], tabTransform))
            TabStripBorder.Resources["TabPlacementTransform"] = tabTransform;
        double tuck = -1 - (_appScaled ? (bottom ? PaneBorder.BorderThickness.Bottom : PaneBorder.BorderThickness.Top) : 0);
        CardRow.Margin = new Thickness(0, bottom ? 3 : show ? tuck : 3, 0, bottom ? tuck : 0);
        TabStripFade.RenderTransform = tabTransform;
        RetroTabJoinLine.VerticalAlignment = bottom ? VerticalAlignment.Top : VerticalAlignment.Bottom;
        RetroTabInnerJoin.VerticalAlignment = bottom ? VerticalAlignment.Top : VerticalAlignment.Bottom;

        // 98SE keeps Win98's single light source when the strip moves below the page, as
        // KillerShell does: the page stays raised and each tab hangs from it with a white left
        // edge and a dark right edge and foot. Flipping the top-strip chrome would flip the light,
        // so RetroTabBorder draws the tabs' edges instead (the template hides their bevels), and
        // the page foot is two lines, black against the tabs (the inner join) over #808080 (the
        // foot shade), broken by the selected tab (PdfViewer.TabStrip.cs).
        bool retroBottom = bottom && Services.ThemeManager.Current == Services.Theme.SE98;
        if (retroBottom) TabStripBorder.Resources["TabRetroBottomEdges"] = true;
        else TabStripBorder.Resources.Remove("TabRetroBottomEdges");
        string joinBrush = retroBottom ? "BevelOuterDarkBrush" : "BevelLightBrush";
        RetroTabInnerJoinLeft.SetResourceReference(Border.BackgroundProperty, joinBrush);
        RetroTabInnerJoinRight.SetResourceReference(Border.BackgroundProperty, joinBrush);
        RetroTabFootShade.Visibility = retroBottom ? Visibility.Visible : Visibility.Collapsed;
        // The full-width gray perimeter belongs to a top strip; the foot lines replace it below.
        if (retroBottom) RetroTabJoinLine.Visibility = Visibility.Collapsed;
        else RetroTabJoinLine.SetResourceReference(VisibilityProperty, "RetroTabJoinVisibility");
        RetroTabInnerJoin.Margin = retroBottom ? new Thickness(0, -1, 0, 0)
            : bottom ? new Thickness(1, -1, 2, 0) : new Thickness(1, 0, 2, -1);
        foreach (string key in TabPlacementMargins)
        {
            if (bottom && Application.Current.TryFindResource(key) is Thickness margin)
            {
                var reversed = ReverseTabVertical(margin);
                if (!Equals(TabStripBorder.Resources[key], reversed)) TabStripBorder.Resources[key] = reversed;
            }
            else TabStripBorder.Resources.Remove(key);
        }
        if (!bottom) return;
        PaneBorder.BorderThickness = ReverseTabVertical(PaneBorder.BorderThickness);
        if (retroBottom)
        {
            // Raised page: the outer gray rule and the white and #dfdfdf highlights run along the
            // top as they do down the left; the shadow runs down the right only. The foot is the
            // join lines in the strip.
            PaneBevelOuterDark.BorderThickness = new Thickness(1, 1, 0, 0);
            PaneBevelInnerDark.BorderThickness = new Thickness(1, 1, 0, 0);
            PaneBevelOuterLight.BorderThickness = new Thickness(0, 0, 1, 0);
            PaneBevelInnerLight.BorderThickness = new Thickness(0);
            return;
        }
        foreach (var bevel in new[] { PaneBevelOuterDark, PaneBevelOuterLight, PaneBevelInnerDark, PaneBevelInnerLight })
            bevel.BorderThickness = ReverseTabVertical(bevel.BorderThickness);
    }

    private static Thickness ReverseTabVertical(Thickness value)
        => new(value.Left, value.Bottom, value.Right, value.Top);
}
