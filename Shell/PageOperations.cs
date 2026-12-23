using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;
using KillerPDF.Services;

namespace KillerPDF.Shell
{
    public partial class MainWindow
    {
        private static readonly TimeSpan ThumbnailRenderDeadline = TimeSpan.FromSeconds(15);

        // A page's annotation space before a turn, for pages drawn since the last reload and for
        // pages that were not. Called while the reload remaps, before the new rotations apply.
        private (int Width, int Height) AnnotationSpaceBeforeTurn(int pageIndex)
        {
            var (visualWidth, visualHeight) = EnsureEngineDocumentSession().VisualPageSize(pageIndex, _pageRotations);
            return PdfEngineBurn.AnnotationSpace(_renderDims, pageIndex, visualWidth, visualHeight);
        }

        // page: the page a menu named; it turns that page, or the whole selection when the page is part of it.
        private void RotatePages_Click(int delta, int? page = null)
        {
            if (_doc is null) return;
            if (!EnsureEditable(continueAfterUnlock: false)) return;
            var selected = PageList.SelectedItems;
            if (selected.Count == 0 && page is null) return;
            try
            {
                UndoEntry? documentUndo = CaptureDocumentUndo();
                var indices = new List<int>();
                if (page is { } clicked)
                    indices.AddRange(Services.PageMenuTarget.Pages(clicked, [.. selected.Cast<PageThumbnailVm>().Select(vm => vm.PageIndex)]));
                else
                    foreach (PageThumbnailVm vm in selected) indices.Add(vm.PageIndex);
                // #169: rotation must not destroy the overlay annotations - the reload's default
                // keepAnnotations:false cleared them all, losing committed unsaved work on the
                // second rotation after placing it. Remap each rotated page's annotations through
                // the turn (render dims are still the pre-turn frame here; the reload clears them)
                // and keep everything through the reload. A page not drawn since the last reload has
                // no cached render dims, so it uses the same canonical annotation space the burn uses.
                int restoreIdx = PageList.SelectedIndex;
                SaveTempAndReload(
                    keepAnnotations: true,
                    remapAnnotations: annotations =>
                    {
                        foreach (var idx in indices)
                            if (annotations.TryGetValue(idx, out var anns))
                            {
                                var (w, h) = AnnotationSpaceBeforeTurn(idx);
                                Services.AnnotationRotate.Remap(anns, delta, w, h);
                            }
                    },
                    remapRotations: rotations =>
                        PdfEngineIntegration.RemapRotationsAfterPageTurns(
                            rotations, indices, delta),
                    documentUndo: documentUndo);
                PageList.SelectedIndex = Math.Min(restoreIdx, PageList.Items.Count - 1);
                // After a rotation the page aspect ratio changes; fit-to-page so the full rotated page is
                // visible regardless of the previous zoom level. Grid keeps its zoom: a page fit there blows
                // the whole grid up to one page's size.
                if (_viewMode != ViewMode.Grid)
                {
                    FitToPage();
                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, (Action)(() =>
                    {
                        if (_viewMode != ViewMode.Grid) FitToPage();
                    }));
                }
                SetStatus(string.Format(Services.Counted.Loc("Str_Rotated", indices.Count), indices.Count));
            }
            catch (Exception ex)
            {
                KillerDialog.Show(this, string.Format(Loc("Str_RotateFailed"), ex.Message), Loc("Str_Dlg_AppTitle"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void Split_Click(object? sender, RoutedEventArgs e)
        {
            if (_doc is null || _currentFile is null) { KillerDialog.Show(this, Loc("Str_Msg_OpenFirst")); return; }
            if (!EnsureMayWrite(PdfOutput.Printable)) return;
            var sourceCurrent = CaptureDocumentOrigin();
            // #484: one window offers pages X to Y (the default, one PDF as before), a typed page list, every page as
            // its own PDF, or a PDF for every few pages; the last two write a folder of files named as the CLI's split.
            int pageCount = _doc.PageCount;
            int[] selected = [.. PageList.SelectedItems.Cast<PageThumbnailVm>().Select(page => page.PageIndex + 1)];
            string documentName = System.IO.Path.GetFileNameWithoutExtension(_suggestedName ?? _originalFile ?? _currentFile);
            var choice = new SplitDialog(this, Loc("Str_Lbl_Extract"), pageCount, selected, InitialPageRange(pageCount),
                PageSplit.BaseName(documentName) ?? "document");
            if (choice.ShowDialog() != true || !sourceCurrent()) return;
            // Where it goes: one PDF asks for a file name, as before; several files ask for a folder, then once
            // before replacing files already there.
            // The build runs off the UI thread and returns what it wrote; the status words are made here afterwards.
            Func<string, Dictionary<int, int>, IProgress<int>, CancellationToken, int> build;
            Func<int, string> done;
            int fileTotal = 1;
            if (choice.Choice is SplitChoice.EveryPage or SplitChoice.EveryN)
            {
                IReadOnlyList<PageSplitPart> parts = PageSplit.Plan(
                    choice.Choice == SplitChoice.EveryPage ? PageSplitMode.EveryPage : PageSplitMode.EveryN,
                    pageCount, choice.PagesPerFile, choice.BaseName);
                var picker = new Controls.FileDialog(Controls.FileDialogMode.Folder)
                    { Title = Loc("Str_Split_ChooseFolder"), HideFilesInFolderMode = true, AcceptHighlightedFolder = true };
                if (_originalFile is not null && System.IO.Path.GetDirectoryName(_originalFile) is { } home)
                    picker.InitialDirectory = home;
                if (picker.ShowDialog(this) != true || !sourceCurrent()) return;
                string folder = picker.FileName;
                if (PageSplit.WouldReplace(folder, parts, _originalFile ?? _currentFile))
                {
                    KillerDialog.Show(this, Loc("Str_Split_ReplacesOpen"), "KillerPDF", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                int existing = PageSplit.Existing(folder, parts).Count;
                if (existing > 0 && (KillerDialog.Show(this, string.Format(Loc("Str_Split_ReplaceExisting"), existing),
                        "KillerPDF", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes || !sourceCurrent()))
                    return;
                fileTotal = parts.Count;
                build = (copy, turns, progress, token) =>
                    PageSplit.Write(copy, folder, parts, turns, overwrite: existing > 0, progress, token);
                done = written => string.Format(Loc("Str_Split_Wrote"), written, folder);
            }
            else
            {
                int[] ordered = [.. choice.Pages];
                var dlg = new Controls.FileDialog(Controls.FileDialogMode.Save)
                              { Filter = Loc("Str_Filter_Pdf") + "|*.pdf", Title = Loc("Str_Dlg_SaveExtractedAs"),
                                CheckFileExists = false, CheckPathExists = true, RequireFilterExtension = true };
                if (dlg.ShowDialog(this) != true || !sourceCurrent()) return;
                build = (copy, turns, _, _) =>
                {
                    PdfEngineIntegration.ExtractPages(copy, dlg.FileName, ordered, turns);
                    return ordered.Length;
                };
                done = _ => string.Format(Services.Counted.Loc("Str_Extracted", ordered.Length), ordered.Length, System.IO.Path.GetFileName(dlg.FileName));
            }
            // Both build from one saved copy of the document as it stands, with the pending page turns applied once.
            string? snapshot = null;
            Border? busy = null;
            CancellationToken token = default;
            bool began = false;
            try
            {
                CommitActiveTextBox();
                var rotations = SnapshotPageRotations();
                SavedCopy extractCopy = WriteSavedCopyToTemp(throwaway: true);
                snapshot = extractCopy.Path;
                // The same overlay and Esc-to-cancel the other long operations use, with a part counter.
                token = BeginCancellableOp(Loc("Str_Op_Operation"));
                began = true;
                string busyFormat = Loc("Str_Busy_Splitting");
                busy = ShowBusyOverlay(string.Format(busyFormat, 1, fileTotal));
                Border overlay = busy;
                var progress = new Progress<int>(finished =>
                    SetBusyMessage(overlay, string.Format(busyFormat, Math.Min(finished + 1, fileTotal), fileTotal)));
                string copy = snapshot;
                int written = await Task.Run(() => build(copy, rotations, progress, token));
                HideBusyOverlay(busy); busy = null;
                SetStatus(extractCopy.Note(done(written), Loc("Str_Save_PicturesSkipped")));
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                SetStatus(Loc("Str_St_SplitCanceled"));
            }
            catch (PageSplitWriteException ex)
            {
                KillerDialog.Show(this, Loc("Str_Err_SplitFailed") + "\n"
                    + string.Format(Loc("Str_Split_PartialFailure"), ex.Written, ex.Total, ex.FailedFile) + "\n" + ex.InnerException!.Message,
                    "KillerPDF", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch (Exception ex)
            {
                KillerDialog.Show(this, Loc("Str_Err_SplitFailed") + "\n" + ex.Message, "KillerPDF", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                if (busy is not null) HideBusyOverlay(busy);
                if (began) EndCancellableOp(token);
                if (snapshot is not null)
                    try { System.IO.File.Delete(snapshot); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        private void Delete_Click(object? sender, RoutedEventArgs e) => DeletePages(null);

        /// <summary>Delete Pages, prefilled with one page (a page's own menu) or else the sidebar selection.</summary>
        private void DeletePages(int? page)
        {
            if (_doc is null) { KillerDialog.Show(this, Loc("Str_Msg_OpenFirst")); return; }
            if (!EnsureEditable(continueAfterUnlock: false)) return;
            var sourceCurrent = CaptureDocumentOrigin();
            string initial = page is int one && one >= 0 && one < _doc.PageCount
                ? (one + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) : InitialPageRange(_doc.PageCount);
            // One step: the dialog shows which pages go and says so on its button, so no Yes/No box follows it.
            var dialog = new DeletePagesDialog(this, _doc.PageCount, initial,
                page => page < PageList.Items.Count ? PageList.Items[page] as PageThumbnailVm : null, GestureFor("Ctrl:Z"));
            if (dialog.ShowDialog() != true || !sourceCurrent()) return;
            int[] selected = [.. dialog.Pages];
            // The dialog refuses an empty range and one that leaves no page; the document can change behind it.
            if (selected.Length == 0 || selected.Length >= _doc.PageCount) return;
            try
            {
                var indices = selected.ToList();
                var removed = indices.ToHashSet();
                int originalPage = Math.Clamp(_currentPage, 0, _doc.PageCount - 1);
                int survivingPage = originalPage;
                while (survivingPage < _doc.PageCount && removed.Contains(survivingPage)) survivingPage++;
                if (survivingPage >= _doc.PageCount)
                {
                    survivingPage = originalPage - 1;
                    while (survivingPage >= 0 && removed.Contains(survivingPage)) survivingPage--;
                }
                int selectedAfterRemoval = Math.Max(0, survivingPage - indices.Count(index => index < survivingPage));
                UndoEntry? documentUndo = CaptureDocumentUndo();
                var annotationBackup = _annotations.ToDictionary(
                    pair => pair.Key, pair => pair.Value);
                try
                {
                    PageAnnotationInsertion.RemovePages(_annotations, indices);
                    SaveTempAndReload(
                        keepAnnotations: true,
                        finalizeSavedFile: path => PdfEngineIntegration.RemovePages(path, indices),
                        selectedPageAfterReload: selectedAfterRemoval,
                        remapRedactionMarks: true,
                        remapRotations: rotations =>
                            PdfEngineIntegration.RemapRotationsAfterPageRemoval(rotations, indices),
                        documentUndo: documentUndo);
                }
                catch
                {
                    _annotations.Clear();
                    foreach (var pair in annotationBackup)
                    {
                        foreach (PageAnnotation annotation in pair.Value)
                            annotation.PageIndex = pair.Key;
                        _annotations[pair.Key] = pair.Value;
                    }
                    throw;
                }
                SetStatus(string.Format(Services.Counted.Loc("Str_Deleted", indices.Count), indices.Count, _doc?.PageCount));
            }
            catch (Exception ex)
            {
                KillerDialog.Show(this, Loc("Str_Err_DeleteFailed") + "\n" + ex.Message, "KillerPDF", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // The pages a page operation starts from: the sidebar selection, else the page in view.
        private string InitialPageRange(int pageCount)
        {
            string initial = string.Join(",", PageList.SelectedItems.Cast<PageThumbnailVm>()
                .Select(page => page.PageIndex + 1).Distinct().Order());
            return initial.Length > 0 ? initial
                : (Math.Clamp(_currentPage, 0, Math.Max(0, pageCount - 1)) + 1).ToString(System.Globalization.CultureInfo.CurrentCulture);
        }

        private void InsertBlankPage_Click(object? sender, RoutedEventArgs e) => InsertBlankPage(null);

        /// <summary>Inserts a blank page after the given page (a page card), or else after the sidebar selection.</summary>
        private void InsertBlankPage(int? after)
        {
            if (_doc is null) { KillerDialog.Show(this, Loc("Str_Msg_OpenFirst")); return; }
            if (!EnsureEditable(continueAfterUnlock: false)) return;
            int insertAfter = after is int page && page >= 0 && page < _doc.PageCount ? page
                : PageList.SelectedIndex >= 0 ? PageList.SelectedIndex : _doc.PageCount - 1;
            int insertIndex = insertAfter + 1;
            var (pageWidth, pageHeight) = EnsureEngineDocumentSession()
                .VisualPageSize(Math.Max(0, insertAfter), _pageRotations);
            var sizeDialog = new BlankPageDialog(this, pageWidth, pageHeight);
            if (sizeDialog.ShowDialog() != true) return;
            try
            {
                UndoEntry? documentUndo = CaptureDocumentUndo();
                var annotationBackup = _annotations.ToDictionary(
                    pair => pair.Key, pair => pair.Value);
                try
                {
                    PageAnnotationInsertion.Shift(_annotations, insertIndex, 1);
                    SaveTempAndReload(
                        keepAnnotations: true,
                        finalizeSavedFile: path =>
                            PdfEngineIntegration.InsertBlankPage(path, insertIndex,
                                sizeDialog.WidthPoints, sizeDialog.HeightPoints),
                        remapRedactionMarks: true,
                        remapRotations: rotations =>
                            PdfEngineIntegration.RemapRotationsAfterPageInsertion(
                                rotations, insertIndex),
                        documentUndo: documentUndo);
                }
                catch
                {
                    _annotations.Clear();
                    foreach (var pair in annotationBackup)
                    {
                        foreach (PageAnnotation annotation in pair.Value)
                            annotation.PageIndex = pair.Key;
                        _annotations[pair.Key] = pair.Value;
                    }
                    throw;
                }
                PageList.SelectedIndex = insertIndex;
                SetStatus(string.Format(Loc("Str_St_InsertedBlank"), insertAfter + 2));
            }
            catch (Exception ex)
            {
                KillerDialog.Show(this, Loc("Str_Err_InsertFailed") + "\n" + ex.Message, "KillerPDF", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // Appends a blank page to the END of the document. Used by the page-agnostic context menu
        // (sidebar empty area / outside the page), where there's no specific page to insert relative to.
        private void AddBlankPageAtEnd()
        {
            if (_doc is null) { KillerDialog.Show(this, Loc("Str_Msg_OpenFirst")); return; }
            if (!EnsureEditable()) return;
            int referencePage = Math.Clamp(PageList.SelectedIndex >= 0
                ? PageList.SelectedIndex : _currentPage, 0, _doc.PageCount - 1);
            var (pageWidth, pageHeight) = EnsureEngineDocumentSession()
                .VisualPageSize(referencePage, _pageRotations);
            var sizeDialog = new BlankPageDialog(this, pageWidth, pageHeight);
            if (sizeDialog.ShowDialog() != true) return;
            try
            {
                int insertIndex = _doc.PageCount;
                SaveTempAndReload(
                    keepAnnotations: true,
                    finalizeSavedFile: path =>
                        PdfEngineIntegration.InsertBlankPage(path, insertIndex,
                            sizeDialog.WidthPoints, sizeDialog.HeightPoints),
                    remapRedactionMarks: true,
                    remapRotations: rotations =>
                        PdfEngineIntegration.RemapRotationsAfterPageInsertion(
                            rotations, insertIndex));
                if (PageList.Items.Count > 0) PageList.SelectedIndex = PageList.Items.Count - 1;
                SetStatus(string.Format(Loc("Str_St_AddedBlank"), _doc?.PageCount));
            }
            catch (Exception ex)
            {
                KillerDialog.Show(this, Loc("Str_Err_AddPageFailed") + "\n" + ex.Message, "KillerPDF", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void MoveUp_Click(object? sender, RoutedEventArgs e)
            => MoveSelectedPage(-1);

        private void MoveDown_Click(object? sender, RoutedEventArgs e)
            => MoveSelectedPage(1);

        private void MoveSelectedPage(int delta)
        {
            if (_doc is null || PageList.SelectedIndex < 0) return;
            int idx = PageList.SelectedIndex;
            int target = idx + delta;
            if (target < 0 || target >= _doc.PageCount) return;
            if (!EnsureEditable(continueAfterUnlock: false)) return;
            try
            {
                IReadOnlyList<int> order = PdfEngineIntegration.PageOrderAfterMove(
                    _doc.PageCount, [idx], delta > 0 ? target + 1 : target);
                SaveTempAndReload(
                    keepAnnotations: true,
                    finalizeSavedFile: path => PdfEngineIntegration.MovePage(path, idx, target),
                    remapAnnotations: annotations => PageAnnotationInsertion.Reorder(annotations, order),
                    remapRedactionMarks: true,
                    remapRotations: rotations =>
                        PdfEngineIntegration.RemapRotationsAfterPageMove(rotations, idx, target),
                    selectedPageAfterReload: target);
            }
            catch (Exception ex)
            {
                KillerDialog.Show(this, string.Format(Loc("Str_Pages_Failed"), ex.Message),
                    Loc("Str_Dlg_AppTitle"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // Page operations that renumber pages without changing their content keep the unsaved
        // overlay annotations. The undo entry is captured before the remap so Undo returns the
        // annotations to their original pages, and a failed rewrite puts them back.
        private void ReloadWithRemappedAnnotations(
            Action<Dictionary<int, List<PageAnnotation>>> remapAnnotations,
            Action<UndoEntry?> reload)
        {
            if (_doc is null || _currentFile is null) return;
            UndoEntry? documentUndo = ActiveViewer.CaptureSerializedDocumentUndoExt(_currentFile);
            var annotationBackup = _annotations.ToDictionary(
                pair => pair.Key, pair => pair.Value);
            try
            {
                remapAnnotations(_annotations);
                reload(documentUndo);
            }
            catch
            {
                _annotations.Clear();
                foreach (var pair in annotationBackup)
                {
                    foreach (PageAnnotation annotation in pair.Value)
                        annotation.PageIndex = pair.Key;
                    _annotations[pair.Key] = pair.Value;
                }
                throw;
            }
        }

        // Cancels the previous thumbnail background load when the file changes.
        // The FOCUSED pane's thumbnail loader token. The panes keep their own (PdfViewer.ThumbCts):
        // one window-wide token had each pane canceling the other's decode.
        private System.Threading.CancellationTokenSource? _thumbCts
        {
            get => ActiveViewer.ThumbCts;
            set => ActiveViewer.ThumbCts = value;
        }

        /// <summary>Re-seat the newly focused pane's thumbnails instead of rebuilding them.
        ///
        /// Not folded into RefreshPageList as a general cache: every other caller is calling it
        /// BECAUSE the pages changed, and a cache keyed on the file path would make those no-op and
        /// leave stale thumbnails on screen. Only a focus switch knows nothing changed.
        ///
        /// Falls back to a full refresh whenever the cache cannot be proven to match.</summary>
        internal void RestorePageListForActivePane()
        {
            var thumbnailOwner = ActiveViewer;
            var proof = thumbnailOwner.DocumentProofView?.CaptureProof();
            var cached = thumbnailOwner.ThumbCache;
            int preservedPage = thumbnailOwner.CurrentPageIndex;

            // A book has no PdfDocument; its pages are counted from the book, and a book still being
            // paginated is still growing, so its list is rebuilt.
            var nativeBook = thumbnailOwner.NativeDocumentRef;
            int? pageCount = nativeBook is null ? _doc?.PageCount
                : nativeBook.IsPaginating ? null : nativeBook.ShownPageCount;
            bool usable = cached != null
                       && pageCount != null
                       && _currentFile != null
                       && thumbnailOwner.ThumbCacheComplete
                       && cached.Length == pageCount
                       && cached.All(item => item.ProofStamp == proof?.Stamp
                           && item.WorkingCmyk == KillerPDF.Services.WorkingCmykProfiles.Generation)
                       && string.Equals(thumbnailOwner.ThumbCacheFile, _currentFile,
                                        System.StringComparison.OrdinalIgnoreCase);

            if (!usable) { RefreshPageList(); return; }

            // No cancel here. The panes own their thumbnail lists and their loader tokens
            // separately, so the other pane's decode is writing into ITS array and should be left
            // to finish - canceling it was what left a pane showing page labels with no pictures
            // after any focus change.
            _sidebarPages.Show(cached);
            ApplyPageThumbnailLayout();
            ActiveViewer.SyncPageListSelection(preservedPage);
        }

        internal void RefreshPageList()
        {
            var thumbnailOwner = ActiveViewer;
            var thumbnailProof = thumbnailOwner.DocumentProofView?.CaptureProof();
            // Thumbnails take the monitor conversion the page takes; a monitor without a profile keeps plain sRGB.
            var thumbnailMonitor = thumbnailOwner.CaptureThumbnailMonitor();
            // Cancel any in-flight thumbnail load for the previous file.
            _thumbCts?.Cancel();
            // Hold the token locally rather than reading it back off _thumbCts. That property
            // forwards to the ACTIVE TAB (PdfViewer.ThumbCts), and both sides are guarded on
            // _active, so with no tab open the write is dropped and the read comes back null.
            // A killerpdf: launch reaches here in exactly that state: it goes to
            // OpenFromExternal, the one startup path that never calls EnsureInitialSession.
            var freshCts = new System.Threading.CancellationTokenSource();
            _thumbCts = freshCts;
            var ct = freshCts.Token;

            var nativeRevision = thumbnailOwner.NativeDocumentRef?.CaptureReadRevision();
            if ((_doc is null && nativeRevision is null) || _currentFile is null)
            {
                _sidebarPages.Show(null);
                return;
            }

            // A book still being paginated lists the pages the views show; more are appended as they are taken in.
            var nativeBook = thumbnailOwner.NativeDocumentRef;
            int    pageCount = nativeBook?.ShownPageCount ?? EnsureEngineDocumentSession().Pages.Count;
            string filePath  = _currentFile;
            OpenedProtection protection = _protection;
            int preservedPage = ActiveViewer.CurrentPageIndex;

            // Snapshot rotations on the UI thread before going to background.
            var rotSnap = new Dictionary<int, int>(_pageRotations);

            // Carry forward any existing thumbnails so the list never flashes blank
            // during reload (e.g. after a rotation).  New thumbnails replace them as
            // the background loader finishes each page.
            // They come from this tab's own list. The list on screen can belong to the tab just left, whose pages are
            // another document's. The file path is not compared: a page edit reloads from a fresh temporary path.
            var oldItems = thumbnailOwner.ThumbCache;

            var items = new PageThumbnailVm[pageCount];
            // Thumbnails show unsaved edits too. Only while this list is the pane's own: a list left behind by a tab
            // switch must not draw another tab's edits.
            var overlayPane = ActiveViewer;
            Func<int, System.Windows.Media.Imaging.BitmapSource, System.Windows.Media.Imaging.BitmapSource> overlay =
                (page, render) => ReferenceEquals(overlayPane.ThumbCache, items) ? overlayPane.ThumbnailOverlayFor(page, render) : render;
            for (int i = 0; i < pageCount; i++)
            {
                rotSnap.TryGetValue(i, out int rot);
                items[i] = nativeRevision is not null ? new PageThumbnailVm(i, nativeRevision, rot, thumbnailProof)
                    : new PageThumbnailVm(i, filePath, protection, rot, thumbnailProof);
                items[i].Overlay = overlay;
            }
            // Seed with stale thumbnail - better than blank while reloading
            if (nativeRevision is null)
                PageThumbnailVm.CarryPictures(oldItems, items, thumbnailProof?.Stamp, KillerPDF.Services.WorkingCmykProfiles.Generation);
            // Draw thumbnails only for the rows the list shows, newest request first, and keep a bounded number:
            // drawing and holding one for every page took about 805 MiB at 10,000 pages and 8 GiB at 100,000.
            // The rows ask through their Thumbnail binding, which the list reads only for rows it realizes.
            var renderer = new ThumbnailSessionOwner<PdfPageRenderSession>();
            PageListThumbnails.Wire(items, renderer, (i, listToken) =>
            {
                rotSnap.TryGetValue(i, out int rot);
                // A hostile page must not pin the thumbnail worker: past the deadline the row stays blank.
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(listToken);
                deadline.CancelAfter(ThumbnailRenderDeadline);
                CancellationToken token = deadline.Token;
                if (nativeRevision is not null)
                    return PageThumbnailVm.BuildNativeThumb(nativeRevision, i, rot, 128, 256, token, thumbnailProof?.Settings,
                        thumbnailMonitor);
                return renderer.Use(() => PdfPageRenderSession.OpenEngineFirst(filePath, 128, 256, protection), renderSession =>
                    PageThumbnailVm.RenderPdfThumbPixels(renderSession, i, rot, token, thumbnailProof?.Settings, thumbnailMonitor)
                        is { } drawn ? PageThumbnailVm.BuildThumbFromRaw(drawn.Pixels, drawn.Width, drawn.Height) : null, token);
            }, thumbnailOwner.MarkThumbnailCacheIncomplete, ct);
            _sidebarPages.Show(items, provisional: nativeBook?.IsPaginating == true);
            ApplyPageThumbnailLayout();
            ActiveViewer.SyncPageListSelection(preservedPage);

            // Hand the array to the pane it belongs to, so focusing away and back can re-seat it
            // rather than decode the document again. RestorePageListForActivePane is the only reader.
            ActiveViewer.ThumbCache     = items;
            ActiveViewer.ThumbCacheFile = filePath;
            ActiveViewer.ThumbCacheComplete = false;

            // Every row draws itself when shown, so the list is complete as it stands and a pane that is focused
            // again reuses it.
            thumbnailOwner.MarkThumbnailCacheComplete(items);
        }
    }
}
