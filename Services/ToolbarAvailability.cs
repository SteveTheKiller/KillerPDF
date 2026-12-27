namespace KillerPDF.Services;

// Which toolbar buttons can be used in the current document state. Free of WPF and of
// MainWindow so the rules can be checked without standing up a window.
internal static class ToolbarAvailability
{
    internal readonly record struct State(bool HasDocument, bool CanUndo, bool CanRedo, bool CanClear,
        int SelectedCount, int SelectedIndex, int PageCount, bool HasReadingDocument = false)
    {
        // What the menu commands' buttons need beside that (MenuCommands.cs).
        public bool IsBook { get; init; }
        public bool CanRemovePassword { get; init; }
        public bool CanPaste { get; init; }
        public bool HasMarkSelected { get; init; }
        public bool CanClearPage { get; init; }
        public bool CanGoBack { get; init; }
        public bool CanGoForward { get; init; }
        public bool TwoPageView { get; init; }
    }

    /// <summary>Whether a toolbar unit's main button runs its command.</summary>
    internal static bool MainEnabled(string id, State state) => id switch
    {
        // Merge builds a new document from the files its dialog picks, so it needs nothing open (#495).
        "new" or "open" or "merge" => true,
        // What a book can do too.
        "pan" or "select" or "close" or "search" => state.HasReadingDocument || state.HasDocument,
        "undo" => state.HasDocument && state.CanUndo,
        "redo" => state.HasDocument && state.CanRedo,
        "clear" => state.HasDocument && state.CanClear,
        "extract" => state.HasDocument && state.SelectedCount > 0,
        "delete" => state.HasDocument && state.SelectedCount > 0 && state.SelectedCount < state.PageCount,
        "moveup" => state.HasDocument && state.SelectedIndex > 0,
        "movedown" => state.HasDocument && state.SelectedIndex >= 0 && state.SelectedIndex < state.PageCount - 1,
        // The menu commands, each as in its menu.
        "import" or "scan" or "convertoffice" => true,
        "selectall" or "fullscreen" => state.HasReadingDocument || state.HasDocument,
        "bookmode" => (state.HasReadingDocument || state.HasDocument) && state.TwoPageView,
        "back" => state.CanGoBack,
        "forward" => state.CanGoForward,
        "converttopdf" => state.IsBook,
        "removepassword" => state.HasDocument && state.CanRemovePassword,
        "paste" => state.HasDocument && state.CanPaste,
        "deleteselected" => state.HasDocument && state.HasMarkSelected,
        "clearpage" => state.HasDocument && state.SelectedCount > 0 && state.CanClearPage,
        "exporttable" or "rotateleft" or "upsidedown" or "rotateright" or "duplicate" or "insertblank" or "insertpages" or "exportpage"
            or "rasterize" or "extractimage" or "paragraph" => state.HasDocument && state.SelectedCount > 0,
        _ => state.HasDocument,
    };

    /// <summary>Whether a unit's group, including any dropdown beside its main button, takes clicks.
    /// Every group follows its main button; Document tools, which kept the Save dropdown open with no
    /// document, have their own sidebar panel.</summary>
    internal static bool GroupEnabled(string id, State state) => MainEnabled(id, state);
}
