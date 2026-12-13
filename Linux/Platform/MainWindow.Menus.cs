// The right-click cards are the Windows window's own code (KEEP in wpf2cs.py). Here is what they ask for that this window
// does its own way, and the thumbnail's card, which has only the page tools that are ported.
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

    /// <summary>A thumbnail's right-click card: the pages it is about, the turns, and the moves. The turns are for every page picked in the sidebar.</summary>
    private ContextMenu BuildPageCard(int page)
    {
        var menu = MakeThemedMenu();
        menu.MinWidth = menu.MaxWidth = 320;
        menu.Items.Add(PageCardHeader(menu, page, PageList.SelectedItems!.Count, page < PageList.Items.Count ? PageList.Items[page] as PageThumbnailVm : null));
        if (TryFindResource("CardMenu") is Style card) menu.Style = card;
        var strip = TileGroups(menu, new CardTile[]
        {
            new(GlyphText(0xE7AD), Loc("Str_Ctx_RotateCCWShort"), "Ctrl:L", () => RotatePages_Click(-90, null), true, true),
            new(GlyphText(0xE895), Loc("Str_Ctx_UpsideDown"), "CtrlShift:U", () => RotatePages_Click(180, null), false, true),
            new(GlyphText(0xE7AD), Loc("Str_Ctx_RotateCWShort"), "Ctrl:R", () => RotatePages_Click(90, null), false, true),
        }, new CardTile[]
        {
            new(GlyphText(0xE8C8), Loc("Str_Ctx_DuplicatePage"), null, () => DuplicatePage(page), false, true),
            new(GlyphText(0xE8B1), Loc("Str_Ctx_ExtractPages"), "AltShift:X", () => Split_Click(this, new RoutedEventArgs()), false, true),
            new(GlyphText(0xE7C3), Loc("Str_Ctx_InsertBlank"), null, () => InsertBlankPage(page), false, true),
        }, new CardTile[]
        {
            new(GlyphText(0xE710), Loc("Str_Ctx_InsertPages"), null, async () => await InsertPagesAt(page), false, true),
            new(GlyphText(0xEB9F), Loc("Str_Ctx_ExportPageImage"), null, () =>
                _ = ExportImagesFlow(string.Join(",", PageList.SelectedItems.Cast<PageThumbnailVm>().Select(vm => vm.PageIndex + 1).Order())), false, true),
            new(GlyphText(0xE932), Loc("Str_Ctx_StampPages"), "S", () => OpenStampTool(page), false, true),
        }, new CardTile[]
        {
            new(GlyphText(0xE74A), Loc("Str_Lbl_MoveUp"), null, () => MoveSelectedPage(-1), false, page > 0),
            new(GlyphText(0xE74B), Loc("Str_Lbl_MoveDown"), null, () => MoveSelectedPage(1), false, page < (_doc?.PageCount ?? 0) - 1),
            new(GlyphText(0xE8CB), Loc("Str_Pages_Reverse"), null, ReversePageOrder, false, true),
        });
        menu.Items.Add(CardSlot(strip, new Thickness(0)));
        FocusFirstActionFromKeyboard(menu, strip);
        return menu;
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
