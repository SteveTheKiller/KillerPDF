using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace KillerPDF.Controls
{
    // The Hand tool (#574): a click does what a click does in the Select tool, and a drag moves the page. The page view
    // takes the press before the page does, so which of the two it is shows only once the pointer moves or lets go.
    public partial class PdfViewer
    {
        // A press that hasn't travelled yet, and the page under it, or no page for one beside the pages.
        private (Point OnScreen, int Page, Canvas? Canvas, Point At)? _handPress;

        // The click before this one landed on nothing, so a second one on the same spot picks the word there.
        private bool _handClickedNothing;

        /// <summary>A press the page takes itself: on a form field, or on the picked mark and its handles, which move and size it.</summary>
        private bool PageTakesHandPress(MouseButtonEventArgs e)
        {
            if (PageCanvasUnderPointer(e) is not { } under)
                return e.OriginalSource is DependencyObject dropDown && IsFormFieldElement(dropDown);   // a field's open list
            Point at = e.GetPosition(under.canvas);
            if (e.OriginalSource is DependencyObject source && IsFormFieldElement(source))
                return !IsMarkOverFormButton(source, at, under.page);
            return IsOnPickedMark(under.page, at);
        }

        private bool IsOnPickedMark(int page, Point at)
        {
            if (_selectedAnnotation is { } picked && picked.PageIndex == page
                && _resizeHandles.Any(handle => new Rect(Canvas.GetLeft(handle), Canvas.GetTop(handle), handle.Width, handle.Height).Contains(at)))
                return true;
            return _selectedSet.Append(_selectedAnnotation).OfType<PageAnnotation>()
                .Any(mark => mark.PageIndex == page && IsDraggable(mark) && HitTestAnnotation(mark, at, out _));
        }

        /// <summary>The second press of a double-click picks the word under it, so copying a word needs no other tool.</summary>
        private bool PickWordInHand(MouseButtonEventArgs e) =>
            e.ClickCount == 2 && _handClickedNothing && _doc is not null
            && PageCanvasUnderPointer(e) is { } under && TrySelectWordAtPosition(under.page, e.GetPosition(under.canvas));

        private void BeginHandPress(MouseButtonEventArgs e)
        {
            var under = PageCanvasUnderPointer(e);
            _handPress = (PagePreviewPanel.PointToScreen(e.GetPosition(PagePreviewPanel)), under?.page ?? -1, under?.canvas,
                under is { } page ? e.GetPosition(page.canvas) : default);
        }

        /// <summary>True while the press can still be a click, so the page stays where it is.</summary>
        private bool HandPressRests(Point inView)
        {
            if (_handPress is not { } press) return false;
            if (DragStartGate.StillAClick(PagePreviewPanel, press.OnScreen, inView)) return true;
            _handPress = null;
            return false;
        }

        private void ClickInHand((Point OnScreen, int Page, Canvas? Canvas, Point At) press)
        {
            _handClickedNothing = false;
            if (press.Canvas is { } canvas)
            {
                _activeCanvas = canvas;
                if (_doc is null)
                {
                    FollowNativeLinkAt(canvas, press.At);
                    return;
                }
                if (PickMarkInHand(press.Page, press.At, canvas)) return;
                if (TryLinkAt(press.Page, press.At, out object? target))
                {
                    FollowLinkTarget(target);
                    return;
                }
                if (_viewMode == ViewMode.Grid) _currentPage = press.Page;
                _handClickedNothing = true;
            }
            ClearSelection();
            ClearTextSelection();
        }

        private bool PickMarkInHand(int page, Point at, Canvas canvas)
        {
            if (!_annotations.TryGetValue(page, out var marks)) return false;
            for (int i = marks.Count - 1; i >= 0; i--)
            {
                PageAnnotation mark = marks[i];
                if (!HitTestAnnotation(mark, at, out Rect bounds)) continue;
                ClearTextSelection();
                if (_viewMode == ViewMode.Grid) _currentPage = page;
                if ((Keyboard.Modifiers & (ModifierKeys.Shift | ModifierKeys.Control)) != 0) ToggleMultiSelect(mark, bounds, canvas);
                else if (mark.GroupId.Length > 0 || mark.PairLinked && mark.PairId.Length > 0) SelectGroup(mark);
                else
                {
                    ClearSelection();
                    RenderAllAnnotations(page);
                    SelectAnnotation(mark, bounds);
                }
                FocusReadingSurfaceExt();   // so the arrow keys and Delete reach the mark
                return true;
            }
            return false;
        }
    }
}
