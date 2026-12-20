// The keys that work on what is being drawn, typed or selected, in the order Shell/KeyboardShortcuts.cs tries them.
using KillerPDF.Controls;
using KillerPDF.Services;

namespace KillerPDF.Shell;

public sealed partial class MainWindow
{
    /// <summary>The arrow being held. The toolkit does not say when a key repeats, and a held arrow is one move to undo.</summary>
    private Key _heldArrow;

    private void CoverWindow(Border overlay)
    {
        Grid.SetRowSpan(overlay, RootGrid.RowDefinitions.Count);
        RootGrid.Children.Add(overlay);
    }

    /// <summary>Escape while work is running asks before it stops it. Work that finishes meanwhile waits for the answer.</summary>
    private void OfferCancel()
    {
        OperationHold? hold = _busyHold;
        hold?.Hold();
        var answered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _busyCancelPrompt = answered.Task;
        try
        {
            if (KillerDialog.Show(this, string.Format(Loc("Str_Dlg_CancelBusy"), _busyOpLabel), "KillerPDF", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                _busyCts?.Cancel();
        }
        finally
        {
            if (ReferenceEquals(hold, _busyHold)) hold?.Release();
            if (ReferenceEquals(_busyCancelPrompt, answered.Task)) _busyCancelPrompt = null;
            answered.SetResult();
        }
    }

    private bool EditKey(KeyEventArgs e, bool typing)
    {
        Key key = e.Key;
        KeyModifiers mods = e.KeyModifiers;
        if (key == Key.Escape && _busyCts is not null) { OfferCancel(); return true; }
        if (_activeTextBox is { IsFocused: true } && mods == KeyModifiers.Control && key is Key.B or Key.I or Key.U)
        {
            if (key == Key.B) _textBold = !_textBold;
            else if (key == Key.I) _textItalic = !_textItalic;
            else _textUnderline = !_textUnderline;
            ApplyTextStyleToSelection();
            ShowTextSettings();
            return true;
        }
        if (typing)
        {
            if (key != Key.Escape || mods != KeyModifiers.None) return false;
            if (ReferenceEquals(e.Source, _searchBox) || ReferenceEquals(e.Source, _replaceBox)) { CloseSearchBar(); return true; }
            if (_activeTextBox is { IsFocused: true }) ActiveViewer.CancelActiveTextEditExt();   // losing the keyboard alone would commit it
            PagePreviewPanel.Focus();
            return true;
        }
        // Page text moved with the arrows is written after a short pause. Any other key writes it first.
        if (key is not (Key.Left or Key.Right or Key.Up or Key.Down or Key.Escape)) ActiveViewer.CommitSourceTextNudge();
        if (mods == KeyModifiers.Shift && _doc is not null)
        {
            if (key == Key.O) { CycleShapeKind(); return true; }
            if (key == Key.M) { CycleMeasureMode(); return true; }
            if (key == Key.H) { ToggleHighlightKind(); return true; }
        }
        if (mods != KeyModifiers.None || TopLevel.GetTopLevel(e.Source as Visual) != this || ToolOptionsBar.OwnsKey(e.Source, key, mods)) return false;
        return key switch
        {
            Key.Escape => Leave(),
            Key.Back => ActiveViewer.RemoveLastMeasurePoint() || Placing(1, ShapePolyBackspace),
            Key.Enter => ActiveViewer.FinishMeasurePlacement() || Placing(3, CommitShapePolygon) || Cropping(() => ActiveViewer.ApplyCropExt([CurrentPageIndex]))
                || ActiveViewer.SwitchSourceTextScopeByKey(),
            Key.Left or Key.Right or Key.Up or Key.Down => Arrow(key),
            _ => false,
        };
    }

    /// <summary>Escape ends a comparison, then drops one thing at a time: what is being placed, the crop, an open card, the find bar, page text on the move, full screen, then the tool.</summary>
    private bool Leave()
    {
        if (_comparisonActive) { EndComparison(closeSplit: true); return true; }
        if (ActiveViewer.CancelMeasurePlacement() ||Placing(1, CancelShapePolygon) || Cropping(ActiveViewer.HideCropConfirmBarExt)) return true;
        if (ShortcutsOverlay.IsVisible) { FadeOverlayOut(ShortcutsOverlay); return true; }
        if (AboutOverlay.IsVisible) { CloseAboutOverlay(); return true; }
        if (_searchBar is { IsVisible: true }) { CloseSearchBar(); return true; }
        if (ActiveViewer.CancelSourceText()) return true;
        if (_fullScreen) { ToggleFullScreen(); return true; }
        if (!HasReadingDocument|| _currentTool == EditTool.Select) return false;
        SetTool(EditTool.Select);
        return true;
    }

    private bool Placing(int points, Action act)
    {
        if (_shapePolyPoints.Count < points) return false;
        act();
        return true;
    }

    private bool Cropping(Action act)
    {
        if (_currentTool != EditTool.Crop || _cropConfirmBar is null) return false;
        act();
        return true;
    }

    /// <summary>An arrow moves what is selected. With nothing selected, left and right turn the page, and up and down scroll it.</summary>
    private bool Arrow(Key key)
    {
        bool again = _heldArrow == key;
        _heldArrow = key;
        if (ActiveViewer.NudgeSelectionExt(new Vector(key == Key.Left ? -1 : key == Key.Right ? 1 : 0, key == Key.Up ? -1 : key == Key.Down ? 1 : 0), createUndo: !again)) return true;
        if (key is Key.Left or Key.Right) return ActiveViewer.NavigatePageStep(key == Key.Left ? -1 : 1);
        if (!HasReadingDocument) return false;
        ScrollOrFlipByKey(up: key == Key.Up);
        return true;
    }

    private void ReleaseKey(Key key)
    {
        ShowHeldLayer(key, down: false);
        if (key == _heldArrow) _heldArrow = Key.None;
        if (key == Key.Space) foreach (var pane in Panes) pane.SyncPanCursorExt();
    }
}
