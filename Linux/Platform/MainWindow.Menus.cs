// The right-click cards. Their frame, nav row, tiles and link test are the Windows window's own code (KEEP in wpf2cs.py).
// Here is which tiles a reader gets; the ones that change the document come in with editing.
using KillerPDF.Controls;
using KillerPDF.Features;
using KillerPDF.Services;
using KillerPdf.Engine.Documents;

namespace KillerPDF.Shell;

public sealed partial class MainWindow
{
    private ContextMenu _ctxMenu = null!;
    private bool HasSelectedText => !string.IsNullOrEmpty(_viewer.SelectedTextRef);
    /// <summary>The nav row's host item draws only the buttons: no highlight, no gutter, no click of its own.</summary>
    private static readonly Avalonia.Controls.Templates.IControlTemplate NavRowTemplate = new Avalonia.Controls.Templates.FuncControlTemplate<MenuItem>((item, _) =>
        new Avalonia.Controls.Presenters.ContentPresenter { [!Avalonia.Controls.Presenters.ContentPresenter.ContentProperty] = item[!HeaderedSelectingItemsControl.HeaderProperty] });
    private void ZoomIn_Click(object sender, RoutedEventArgs e) => Zoom(1);
    private void ZoomOut_Click(object sender, RoutedEventArgs e) => Zoom(-1);
    private void ToggleBookMode()
    {
        App.SetSetting("TwoPageBook", PdfViewer.BookMode ? "0" : "1");
        _viewer.ReapplyViewMode();
    }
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

    private void PopulateContextMenu(Point at, int page)
    {
        _ctxMenu.Items.Clear();
        if (LinkAt(at, page) is { } link) { AddObjectCard(_ctxMenu, ForReading(_viewer.LinkCardExt(link.target, link.annotIndex, page))); return; }
        if (!HasSelectedText && _viewer.CommentAtExt(page, at) is { } comment) { AddCard(_ctxMenu, CommentTiles(comment)); return; }
        AddNavRow(_ctxMenu, page);
        AddGroups(_ctxMenu, Turns(page), ChangePage(page, new CardTile(GlyphText(0xE74D), Loc("Str_Ctx_DeletePage"), null, () => DeletePages(page), false, true)), TextTiles());
    }
    /// <summary>The three turns, first on every page card. With no page named they turn the pages picked in the sidebar.</summary>
    private CardTile[] Turns(int? page) =>
    [
        new(GlyphText(0xE7AD), Loc("Str_Ctx_RotateCCWShort"), "Ctrl:L", () => RotatePages_Click(-90, page), true, true),
        new(GlyphText(0xE72C), Loc("Str_Ctx_UpsideDown"), "CtrlShift:U", () => RotatePages_Click(180, page), false, true),
        new(GlyphText(0xE7AD), Loc("Str_Ctx_RotateCWShort"), "Ctrl:R", () => RotatePages_Click(90, page), false, true),
    ];
    private CardTile[] ChangePage(int page, params CardTile[] last) =>
    [
        new(GlyphText(0xE8C8), Loc("Str_Ctx_DuplicatePage"), null, () => DuplicatePage(page), false, true),
        new(GlyphText(0xE8A5), Loc("Str_Ctx_InsertBlank"), null, () => InsertBlankPage(page), false, true), .. last,
    ];
    private void AddGroups(ContextMenu menu, params IEnumerable<CardTile>[] groups)
    {
        if (TryFindResource("CardMenu") is Style card) menu.Style = card;
        var strip = TileGroups(menu, groups);
        menu.Items.Add(CardSlot(strip, new Thickness(0)));
        FocusFirstActionFromKeyboard(menu, strip);
    }

    /// <summary>A thumbnail's right-click card: the pages it is about, the turns, and the moves.</summary>
    private ContextMenu BuildPageCard(int page)
    {
        var menu = MakeThemedMenu();
        menu.MinWidth = menu.MaxWidth = 320;
        menu.Items.Add(PageCardHeader(menu, page, PageList.SelectedItems!.Count, page < PageList.Items.Count ? PageList.Items[page] as PageThumbnailVm : null));
        AddGroups(menu, Turns(null), ChangePage(page, new CardTile(GlyphText(0xE8CB), Loc("Str_Pages_Reverse"), null, ReversePageOrder, false, true)), new CardTile[]
        {
            new(GlyphText(0xE74A), Loc("Str_Lbl_MoveUp"), null, () => MoveSelectedPage(-1), false, page > 0),
            new(GlyphText(0xE74B), Loc("Str_Lbl_MoveDown"), null, () => MoveSelectedPage(1), false, page < (_doc?.PageCount ?? 0) - 1),
        });
        return menu;
    }
    /// <summary>Which side the sidebar is on is not a choice here yet.</summary>
    private static void AppendSidebarSideSection(ContextMenu menu) { }
    private static Button TurnedAround(Button button)
    {
        button.RenderTransform = new ScaleTransform(-1, 1);
        button.RenderTransformOrigin = RelativePoint.Center;
        return button;
    }
    private CardTile[] TextTiles()
    {
        CardTile all = new("", Loc("Str_Ctx_SelectAll"), "Ctrl:A", _viewer.SelectAllTextExt, false, true);
        return HasSelectedText ? [new("", Loc("Str_Ctx_Copy"), "Ctrl:C", _viewer.CopySelectedTextExt, false, true), all] : [all];
    }
    private CardTile[] CommentTiles(PdfCommentInfo comment)
    {
        AddNavRow(_ctxMenu, comment.PageIndex);
        string author = string.IsNullOrWhiteSpace(comment.Author) ? Loc("Str_Comments_NoAuthor") : comment.Author;
        _ctxMenu.Items.Add(ObjectCardHeader(Loc("Str_Annot_Comment"), author + " · " + string.Format(Loc("Str_PageLabel"), comment.PageIndex + 1)));
        return [new("", Loc("Str_Ctx_CopyText"), null, () => CopyCommentText(comment), false, comment.Contents.Length > 0)];
    }
    /// <summary>The menu for the gray area around the page.</summary>
    private void FillPageAgnosticMenu(ContextMenu menu)
    {
        AddNavRow(menu, zoomIn: "", zoomOut: "");
        AddCard(menu, [new("", Loc("Str_Ctx_SelectAll"), "Ctrl:A", _viewer.SelectAllTextExt, false, true),
            new(GlyphText(0xE8A5), Loc("Str_Ctx_AddBlankPage"), null, AddBlankPageAtEnd, false, _doc is not null)]);
    }
    private void AddCard(ContextMenu menu, CardTile[] tiles, int columns = 3)
    {
        if (TryFindResource("CardMenu") is Style card) menu.Style = card;
        var strip = QuickStrip(menu, columns, tiles);
        menu.Items.Add(CardSlot(strip, new Thickness(0)));
        FocusFirstActionFromKeyboard(menu, strip);
    }

    /// <summary>An object's card with only the tiles that read it: open, copy its text, copy its name.</summary>
    private static ViewerObjectCard ForReading(ViewerObjectCard card) => card with
    {
        Delete = null, CardKey = null,
        Rows = [.. card.Rows.Select(row => row.Where(t => t.Glyph is "" or "" or "").Select(t => t with { SpareId = null }).ToArray()).Where(row => row.Length > 0)],
    };

    /// <summary>The Menu key or Shift+F10: the page's menu in the middle of the page.</summary>
    private void OpenPageMenuFromKeyboard()
    {
        int page = CurrentPageIndex;
        if (_doc is null || _viewer.VisibleCanvasForPageExt(page) is not { } canvas) return;
        PopulateContextMenu(_viewer.RenderDimsRef.TryGetValue(page, out var drawn) ? new Point(drawn.w / 2.0, drawn.h / 2.0) : default, page);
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
    void IViewerHost.ShowObjectCard(PdfViewer viewer, ViewerObjectCard card, Avalonia.Controls.Control target) => ShowObjectCard(ForReading(card), target);
    void IViewerHost.FillCardMenu(ContextMenu menu, int columns, IReadOnlyList<ViewerCardTile> tiles) => AddCard(menu, [.. tiles.Select(ToCardTile)], columns);
    void IViewerHost.SetTabPlacement(bool bottom) => SetTabPlacement(bottom);
}
