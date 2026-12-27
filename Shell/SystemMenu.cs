using System;
using System.Collections.Generic;
#if NET48 || WINDOWS
using System.Runtime.InteropServices;
#endif
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
#if NET48 || WINDOWS
using System.Windows.Interop;
#endif
using System.Windows.Media;
using KillerFamily.Accessibility;

// ============================================================
// THEMED WINDOWS SYSTEM MENU
//
// WindowChrome turns the title bar into a real native caption, which is what buys free snap,
// drag and double-click-maximize - but it also means Windows answers a caption right-click
// (and Alt+Space) with its own stock white HMENU. That menu is drawn by Win32, not WPF, so no
// brush, style or theme in the app can reach it. The ONLY way to theme it is to suppress the
// two messages that raise it and show our own.
//
// So: swallow them and pop the family card instead (CardMenu with a CardBuilder tile grid, the tab
// and page cards' look, in place of the old text-row menu). The card is a
// grid three tiles across with no header, packed in order, Close last. Each window tile posts back the
// exact WM_SYSCOMMAND the native menu would have sent, so behavior is identical - including Move
// and Size, which hand off to Windows' own modal drag loops.
//
// ---- Wiring it up -------------------------------------------------------------------------
//   1. Drop this file in as a MainWindow partial and fix the namespace.
//   2. The window needs an HwndSource hook. If Chrome.cs already has a WndProc, add this as the
//      FIRST thing it does:
//
//          if (TryHandleSystemMenu(msg, wParam, lParam)) { handled = true; return IntPtr.Zero; }
//
//   3. Chrome.cs must define `private const int HTCAPTION = 2;` (most already do).
//   4. Add the six Str_Sys_* keys to en-US.xaml at minimum. Missing keys fall back to English
//      rather than rendering the key name, so a half-translated locale still reads correctly.
//
// TRAP (KillerPDF, 2026-07-31): an Absolute-placement ContextMenu with no PlacementTarget has
// NO inheritance context, so it only sees APP-level implicit styles. An app that keeps its
// ContextMenu/MenuItem styles in the window's resources (KillerPDF does) gets the stock white
// menu. ShowSystemMenu below therefore sets PlacementTarget = this - harmless with
// PlacementMode.Absolute (it supplies the resource context without affecting position). Do not
// remove it when porting.
//
// Originally written for KillerScan; KillerShell's older Minimize/Maximize/Close-only copy in
// Chrome.cs was replaced with this file on 2026-10-23, when Close gained Windows' Alt+F4 hint and
// the default item its bold. Ported into
// the kit 2026-07-30 because three of five apps were still showing the stock white menu.
//
// ---- App hooks (optional partial methods; leave them out to keep the kit menu) -----------
//   UseSystemMenuAccessKeys(ref use): set true to handle Windows' access letters (R, M, S, N, X
//      and C) while the card is open.
//   CustomizeSystemMenu(menu): runs on each new card after the kit sets CardMenu, for an app
//      that sets text options on its code-made menus. It must not replace the style.
//   AddSystemMenuTiles(groups): runs on each open. The second row (Move, Size) has one free spot
//      for an app tile (groups[1].Add), and the last row has two before Close
//      (groups[2].InsertRange(0, ...)). The groups only order the tiles: the card packs them three
//      across, so six tiles make two full rows. Close stays last.
//   SystemMenuOpening(): runs each time the card opens, before it is built.
// ============================================================
namespace KillerPDF.Shell
{
    public partial class MainWindow
    {
        private const int WM_NCRBUTTONUP = 0x00A5;
        private const int WM_SYSCOMMAND  = 0x0112;

        private const int SC_SIZE     = 0xF000;
        private const int SC_MOVE     = 0xF010;
        private const int SC_MINIMIZE = 0xF020;
        private const int SC_MAXIMIZE = 0xF030;
        private const int SC_CLOSE    = 0xF060;
        private const int SC_KEYMENU  = 0xF100;
        private const int SC_RESTORE  = 0xF120;

        private ContextMenu? _sysMenu;

#if NET48 || WINDOWS
        /// <summary>
        /// Call from WndProc. Returns true when the message was ours and the native menu should
        /// be suppressed.
        /// </summary>
        private bool TryHandleSystemMenu(int msg, IntPtr wParam, IntPtr lParam)
        {
            // Right-click on the caption.
            if (msg == WM_NCRBUTTONUP && wParam.ToInt64() == HTCAPTION)
            {
                ShowSystemMenu(ScreenPointFromLParam(lParam));
                return true;
            }

            // Alt+Space. SC_KEYMENU with a space is the keyboard route to the same menu; masking
            // the low nibble is required because Windows packs state into it.
            if (msg == WM_SYSCOMMAND && (wParam.ToInt64() & 0xFFF0) == SC_KEYMENU && lParam.ToInt64() == ' ')
            {
                ShowSystemMenu(null);
                return true;
            }

            return false;
        }

        /// <summary>lParam of a non-client mouse message packs screen coords as two shorts.</summary>
        private static Point ScreenPointFromLParam(IntPtr lParam)
        {
            int v = unchecked((int)lParam.ToInt64());   // ToInt32 throws on a 64-bit value
            return new Point((short)(v & 0xFFFF), (short)((v >> 16) & 0xFFFF));
        }

        private void ShowSystemMenu(Point? screenPoint)
        {
            if (_sysMenu is { IsOpen: true }) _sysMenu.IsOpen = false;
            SystemMenuOpening();
            bool maximized = WindowState == WindowState.Maximized;
            // Built fresh on every open, so each tile's dimmed state matches the window as it is now.
            _sysMenu = BuildSystemMenu(maximized);
            bool keyboard = screenPoint is null;

            // See the TRAP note in the header: without a PlacementTarget an Absolute-placement
            // menu has no inheritance context and misses window-level implicit styles.
            _sysMenu.PlacementTarget = this;
            _sysMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Absolute;
            Point at;
            if (screenPoint is { } p)
            {
                // Screen pixels -> DIP, so the menu lands under the cursor at any DPI.
                var src = PresentationSource.FromVisual(this);
                if (src?.CompositionTarget is { } ct) p = ct.TransformFromDevice.Transform(p);
                at = p;
            }
            else
            {
                // Keyboard route: hang it under the top-left of the window, like Windows does.
                // While maximized Left/Top keep the RESTORE position, which put the menu where the
                // restored window would sit, possibly on another monitor, so the real screen
                // position is used there. A normal window keeps Left/Top, the same point.
                if (maximized)
                {
                    Point corner = PointToScreen(new Point(8, 36));
                    if (PresentationSource.FromVisual(this)?.CompositionTarget is { } target)
                        corner = target.TransformFromDevice.Transform(corner);
                    at = corner;
                }
                else
                {
                    at = new Point(Left + 8, Top + 36);
                }
            }

            // The point is where the visible card starts, so its shadow halo (the MenuRoot margin,
            // read the way FlyoutPlacement reads it) goes before it.
            _sysMenu.ApplyTemplate();
            Thickness halo = _sysMenu.Template?.FindName("MenuRoot", _sysMenu) is FrameworkElement card ? card.Margin : default;
            Point origin = SystemMenuOrigin(at, halo);
            _sysMenu.HorizontalOffset = origin.X;
            _sysMenu.VerticalOffset = origin.Y;

            if (keyboard && _sysMenuTiles is { } tiles)
            {
                // Alt+Space: focus lands on the first tile that applies, so the arrows and Enter work at once. Close
                // is the last tile, so Alt+Space, Enter never closes the window.
                var windowCard = _sysMenu;
                windowCard.Opened += (_, _) => windowCard.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, new Action(() =>
                {
                    if (!windowCard.IsOpen) return;
                    foreach (var tile in FindTiles(tiles))
                        if (tile.IsEnabled && tile.IsVisible && tile.Focusable) { tile.Focus(); return; }
                }));
            }
            _sysMenu.IsOpen = true;
            Controls.Anim.FadeIn(_sysMenu);
        }
#endif

        /// <summary>The popup origin that puts the visible card, not its transparent halo, at
        /// <paramref name="cardCorner"/>. Both are in DIPs.</summary>
        internal static Point SystemMenuOrigin(Point cardCorner, Thickness halo)
            => new(cardCorner.X - halo.Left, cardCorner.Y - halo.Top);

        partial void UseSystemMenuAccessKeys(ref bool use);
        partial void CustomizeSystemMenu(ContextMenu menu);
        partial void AddSystemMenuTiles(List<List<KillerFamily.Controls.CardTile>> groups);
        partial void SystemMenuOpening();

        // The open card's tile grid, where keyboard focus starts.
        private FrameworkElement? _sysMenuTiles;

        /// <summary>
        /// The window card's tiles, in order, packed three across on the family card grid (CardBuilder.TileStrip):
        /// the window's size states; Move and Size with the third spot left to the app; then two app
        /// spots and Close, last as the family puts a destructive tile (AddSystemMenuTiles fills the free spots). A
        /// tile that does not apply stays in its spot, dimmed, as Windows grays it: no Restore for a normal window,
        /// no Maximize, Move or Size for a maximized one. Every codepoint was verified present in segmdl2.ttf by
        /// RENDERING it. E921/E922/E923 are the caption buttons' own glyphs, so the card and the caption agree; E7C2
        /// is the four-way move arrow, which the kit draws because Windows 10 may not have it. For Size the kit draws an arrow
        /// from corner to corner, since E743, which still names the tile, doesn't say resize. E8BB is the caption's Close.
        /// </summary>
        internal static List<List<KillerFamily.Controls.CardTile>> SystemMenuTiles(bool maximized, Func<string, string, string> text, Action<int> send)
        {
            KillerFamily.Controls.CardTile Tile(string key, string fallback, int cmd, int glyph, bool enabled, string? keys = null)
                => new(char.ConvertFromUtf32(glyph), text(key, fallback), keys, () => send(cmd), false, enabled);
            return
            [
                [
                    Tile("Str_Sys_Minimize", "Minimize", SC_MINIMIZE, 0xE921, true),
                    Tile("Str_Sys_Maximize", "Maximize", SC_MAXIMIZE, 0xE922, !maximized),
                    Tile("Str_Sys_Restore",  "Restore",  SC_RESTORE,  0xE923, maximized),
                ],
                [
                    Tile("Str_Sys_Move",  "Move",  SC_MOVE,  0xE7C2, !maximized) with { Drawing = KillerFamily.Controls.IconDrawing.MoveArrows },
                    Tile("Str_Sys_Size",  "Size",  SC_SIZE,  0xE743, !maximized) with { Drawing = KillerFamily.Controls.IconDrawing.ResizeArrow },
                ],
                [
                    Tile("Str_Sys_Close", "Close", SC_CLOSE, 0xE8BB, true, "Alt+F4"),
                ],
            ];
        }

        /// <summary>
        /// The card's tiles in the order they show, packed three across rather than one group per row, so an app
        /// that leaves spots free gets full rows (six tiles make two rows of three) instead of a short row with
        /// Close alone. A seventh tile would sit alone on a third row, so the dimmed one of Maximize and Restore
        /// steps out and the card stays two rows of three; only one of them applies at a time.
        /// </summary>
        internal static List<KillerFamily.Controls.CardTile> PackSystemMenuTiles(List<List<KillerFamily.Controls.CardTile>> groups)
        {
            var tiles = new List<KillerFamily.Controls.CardTile>();
            foreach (var group in groups) tiles.AddRange(group);
            if (tiles.Count % 3 == 1 && groups[0].Find(t => !t.Enabled) is { } dimmed) tiles.Remove(dimmed);
            return tiles;
        }

        private ContextMenu BuildSystemMenu(bool maximized)
        {
            var menu = new ContextMenu();
            menu.SetResourceReference(StyleProperty, "CardMenu");
            CustomizeSystemMenu(menu);
            // Loc() returns the key itself when a string is missing; fall back to English so a
            // half-translated locale never shows "Str_Sys_Move" on a tile.
            Func<string, string, string> text = (key, fallback) => Loc(key) is var s && s != key ? s : fallback;
            var groups = SystemMenuTiles(maximized, text, SendSysCommand);
            AddSystemMenuTiles(groups);
            var strip = KillerFamily.Controls.CardBuilder.TileStrip(menu, "Window", 3, PackSystemMenuTiles(groups));
            _sysMenuTiles = strip;
            menu.Items.Add(KillerFamily.Controls.CardBuilder.Slot(strip, new Thickness(0)));

            bool accessKeys = false;
            UseSystemMenuAccessKeys(ref accessKeys);
            if (accessKeys)
            {
                // Windows' access letters, handled while the card is open.
                menu.KeyDown += (_, e) =>
                {
                    if (Keyboard.Modifiers != ModifierKeys.None) return;
                    int cmd = e.Key switch
                    {
                        Key.R => maximized ? SC_RESTORE : 0, Key.M => maximized ? 0 : SC_MOVE, Key.S => maximized ? 0 : SC_SIZE,
                        Key.N => SC_MINIMIZE, Key.X => maximized ? 0 : SC_MAXIMIZE, Key.C => SC_CLOSE, _ => 0,
                    };
                    if (cmd == 0) return;
                    menu.IsOpen = false;
                    SendSysCommand(cmd);
                    e.Handled = true;
                };
            }
            return menu;
        }

        private static IEnumerable<ButtonBase> FindTiles(DependencyObject root)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is ButtonBase button) yield return button;
                foreach (var inner in FindTiles(child)) yield return inner;
            }
        }

#if NET48 || WINDOWS
        private void SendSysCommand(int cmd)
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            // Post rather than Send: the menu is still closing, and SC_MOVE / SC_SIZE start a
            // modal loop that must not run inside the click handler.
            PostMessage(hwnd, WM_SYSCOMMAND, new IntPtr(cmd), IntPtr.Zero);
        }

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);
#endif
    }
}
