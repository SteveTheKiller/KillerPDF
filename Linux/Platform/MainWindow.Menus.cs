// The right-click cards are the Windows window's own code (KEEP in wpf2cs.py). Here is what they ask for that this window
// does its own way.
using KillerPDF.Controls;
using KillerPDF.Features;
using KillerPDF.Services;

namespace KillerPDF.Shell;

public sealed partial class MainWindow
{
    private ContextMenu _ctxMenu = null!;
    private bool HasSelectedText => !string.IsNullOrEmpty(_viewer.SelectedTextRef);
    /// <summary>The nav row's host item draws only the buttons: no highlight, no gutter, no click of its own.</summary>
    private static readonly Avalonia.Controls.Templates.IControlTemplate NavRowTemplate = new Avalonia.Controls.Templates.FuncControlTemplate<MenuItem>((item, _) =>
        new Avalonia.Controls.Presenters.ContentPresenter { [!Avalonia.Controls.Presenters.ContentPresenter.ContentProperty] = item[!HeaderedSelectingItemsControl.HeaderProperty] });
    private void SetTabPlacement(bool bottom)
    {
        _viewer.SetTabPlacement(bottom);
        App.SetSetting("TabsAtBottom", bottom ? "1" : "0");
    }

    private void BuildContextMenu()
    {
        _ctxMenu = MakeThemedMenu();
        _viewer.AttachContextMenuExt(_ctxMenu);
        _viewer.SetTabPlacement(App.GetSetting("TabsAtBottom") == "1");
    }

    /// <summary>Which side the sidebar is on is not a choice here yet.</summary>
    private static void AppendSidebarSideSection(ContextMenu menu) { }
    private void AddCard(ContextMenu menu, CardTile[] tiles, int columns)
    {
        if (TryFindResource("CardMenu") is Style card) menu.Style = card;
        var strip = QuickStrip(menu, columns, tiles);
        menu.Items.Add(CardSlot(strip, new Thickness(0)));
        FocusFirstActionFromKeyboard(menu, strip);
    }

    /// <summary>The Menu key or Shift+F10: the selected mark's card, or the page's menu in the middle of the page.</summary>
    private void OpenPageMenuFromKeyboard()
    {
        int page = _selectedAnnotation?.PageIndex ?? CurrentPageIndex;
        if (_doc is null || _viewer.VisibleCanvasForPageExt(page) is not { } canvas) return;
        PopulateContextMenu(_viewer.RenderDimsRef.TryGetValue(page, out var drawn) ? new Point(drawn.w / 2.0, drawn.h / 2.0) : default, page, _selectedAnnotation);
        var place = _ctxMenu.Placement;
        _ctxMenu.PlacementTarget = canvas; _ctxMenu.Placement = PlacementMode.Center;
        void Restore(object? s, RoutedEventArgs e) { _ctxMenu.Placement = place; _ctxMenu.Closed -= Restore; }
        _ctxMenu.Closed += Restore;
        _ctxMenu.IsOpen = true;
    }

    // ---- What the viewer asks for ----
    void IViewerHost.PopulateContextMenu(PdfViewer viewer, Point point, int page) => PopulateContextMenu(point, page);
    void IViewerHost.ViewerBackgroundRightClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => DocPaneBackground_RightClick(sender, e);
    ContextMenu IViewerHost.MakeThemedMenu() => MakeThemedMenu();
    MenuItem IViewerHost.MakeMenuItem(string header, RoutedEventHandler click, string? gesture, string? glyph) => MakeMenuItem(header, click, gesture, glyph);
    void IViewerHost.ShowObjectCard(PdfViewer viewer, ViewerObjectCard card, Avalonia.Controls.Control target) => ShowObjectCard(card, target);
    void IViewerHost.FillCardMenu(ContextMenu menu, int columns, IReadOnlyList<ViewerCardTile> tiles) => AddCard(menu, [.. tiles.Select(ToCardTile)], columns);
    void IViewerHost.SetTabPlacement(bool bottom) => SetTabPlacement(bottom);
}
