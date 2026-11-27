using Xunit;
using static KillerPDF.Tests.ViewerSourcePin;

namespace KillerPDF.Tests;

// SOURCE PIN. The viewer and the native page window are not compiled into this project, and a real right click needs a
// desktop session; the 1.9.8 window check replays the button on the page window and counts what reaches the overlay.
public sealed class PageRightClickPinTests
{
    // A page drawn by the native page window (Single view, page at rotation 0, as after Rotate Left on a page stored at
    // 90) sits under a clear overlay, so the right button lands on the page window. It used to stop there.
    [Fact]
    public void TheNativePageWindowPassesTheRightButtonToTheOverlay()
    {
        string host = Source("Services", "Presentation", "WindowsPdfViewportHost.cs");
        string input = Source("Services", "Presentation", "WindowsPdfViewportHost.Input.cs");

        Assert.Contains("else if (hwnd == Viewport && message is 0x204 or 0x205)\n            handled = BridgeRightMouse(message, wParam, lParam);", host.ReplaceLineEndings("\n"));
        Assert.Contains("else if (hwnd == Viewport && message == 0x7B)\n            handled = Overlay is not null;", host.ReplaceLineEndings("\n"));
        string bridge = Between(input, "bool BridgeRightMouse(uint message, nint wParam, nint lParam)", "return PostMessage(overlay.Handle, message, wParam, packed);");
        Assert.Contains("if (!ClientToScreen(Viewport, ref point) || !ScreenToClient(overlay.Handle, ref point)) return false;", bridge);
        Assert.Contains("if (message == 0x204 && !PostMessage(overlay.Handle, 0x200, wParam, packed)) return false;", bridge);
    }

    // The primary tile shows one page while the current page can be another tile in Grid or Two-Page. The menu is
    // built for the page the tile shows, so another page's links are never offered on it.
    [Fact]
    public void ThePrimaryTileMenuIsBuiltForThePageItShows()
    {
        string tabs = Viewer("PdfViewer.Tabs.cs");
        string attach = Between(tabs, "internal void AttachContextMenuExt(System.Windows.Controls.ContextMenu menu)", "internal void FlushOwnRenderCaches()");

        Assert.Contains("int page = _annotationCanvas.Tag is int shown ? shown : Math.Max(0, _currentPage);", attach);
        Assert.Contains("PopulateContextMenu(System.Windows.Input.Mouse.GetPosition(_annotationCanvas), page);", attach);
        Assert.DoesNotContain("Math.Max(0, _currentPage));", attach);
    }

    // A page fit in Grid zooms the whole grid to one page's size.
    [Fact]
    public void RotatingInGridKeepsTheGridZoom()
    {
        string ops = Source("Shell", "PageOperations.cs");
        string rotate = string.Concat(Between(ops, "RotatePages_Click", "if (_viewMode != ViewMode.Grid) FitToPage();").Where(c => !char.IsWhiteSpace(c)));

        Assert.Contains("if(_viewMode!=ViewMode.Grid){FitToPage();", rotate);
    }
}
