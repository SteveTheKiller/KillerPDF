using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;

namespace KillerPDF.Screens
{
    /// <summary>The desktop outline panel's bookmark menu (Shell/SidebarOutline.cs): rename, add a child, point at
    /// this page, move up or down, delete, and add or delete them all. Each is one change Undo takes back.</summary>
    internal static class OutlineEditing
    {
        internal static IEnumerable<(string Text, string? Icon, bool IsChosen, Action Action)> Actions(AppView app, PdfBookmarkInfo item)
        {
            var w = app.Kit.W;
            var identity = (item.ObjectNumber, item.Generation);
            var (index, count) = Position(app.Reading!.File.Outline, identity);
            yield return (w["Ctx_BmRename"], "rename", false, () => _ = Rename(app, item));
            yield return (w["Ctx_BmAddChild"], "plus", false, () => _ = Add(app, item));
            yield return (w["Ctx_BmSetDest"], "page", false, () => _ = Point(app, item));
            if (index > 0) yield return (w["Ctx_BmMoveUp"], "up", false, () => _ = Move(app, item, -1));
            if (index >= 0 && index < count - 1) yield return (w["Ctx_BmMoveDown"], "down", false, () => _ = Move(app, item, 1));
            yield return (w["Ctx_BmDelete"], "trash", false, () => _ = Delete(app, item));
        }

        internal static async Task Rename(AppView app, PdfBookmarkInfo item)
        {
            string? title = await Dialogs.Line(app, app.Kit.W["Ctx_BmRename"], item.Title, app.Kit.W["Btn_OK"], t => t.Trim().Length == 0 ? "" : null);
            if (title == null || title.Trim() == item.Title) return;
            await Rename(app, item, title.Trim());
        }

        internal static Task Rename(AppView app, PdfBookmarkInfo item, string title) =>
            Apply(app, items => Transform(items, Id(item), b => b with { Title = title }));

        /// <summary>A bookmark to the page being read, at the end of the outline or of <paramref name="parent"/>'s
        /// children, titled as the desktop titles it unless another title is typed.</summary>
        internal static async Task Add(AppView app, PdfBookmarkInfo? parent)
        {
            int page = app.Reading!.Page;
            string? title = await Dialogs.Line(app, app.Kit.W[parent == null ? "Ctx_BmAdd" : "Ctx_BmAddChild"],
                app.Kit.W.Of("Bm_DefaultTitle", page + 1), app.Kit.W["Ctx_BmAdd"], t => t.Trim().Length == 0 ? "" : null);
            if (title == null) return;
            await Add(app, parent, title.Trim(), page);
        }

        internal static Task Add(AppView app, PdfBookmarkInfo? parent, string title, int page)
        {
            var added = new PdfBookmarkInfo
            {
                ObjectNumber = 0, Generation = 0, Title = title, IsOpen = true, Style = PdfBookmarkStyle.Regular,
                DestinationPageIndex = page, Destination = PdfDestination.At(), Children = [],
            };
            return Apply(app, items => parent == null ? [.. items, added]
                : Transform(items, Id(parent), b => b with { Children = [.. b.Children, added] }));
        }

        internal static Task Point(AppView app, PdfBookmarkInfo item)
        {
            int page = app.Reading!.Page;
            return Apply(app, items => Transform(items, Id(item), b => b with { DestinationPageIndex = page, NamedDestination = null, Destination = PdfDestination.At() }));
        }

        internal static Task Move(AppView app, PdfBookmarkInfo item, int by) => Apply(app, items => Move(items, Id(item), by));

        internal static async Task Delete(AppView app, PdfBookmarkInfo item)
        {
            int total = Count(item);
            // One with children under it is asked about first, as on the desktop, counting all it takes, which is
            // always more than one.
            if (total > 1 && !await Dialogs.Ask(app, app.Kit.W["Ctx_BmDelete"], app.Kit.W.Of("Bm_DeleteMulti", total), "trash", app.Kit.W["Ctx_BmDelete"])) return;
            await Apply(app, items => Remove(items, Id(item)));
        }

        internal static async Task DeleteAll(AppView app)
        {
            if (app.Reading!.File.Outline.Count == 0) return;
            if (!await Dialogs.Ask(app, app.Kit.W["Ctx_BmDeleteAll"], app.Kit.W["Bm_DeleteAllConfirm"], "trash", app.Kit.W["Ctx_BmDeleteAll"])) return;
            await Apply(app, _ => []);
        }

        /// <summary>Writes the outline <paramref name="edit"/> makes from the one the file has.</summary>
        internal static Task Apply(AppView app, Func<IReadOnlyList<PdfBookmarkInfo>, IReadOnlyList<PdfBookmarkInfo>> edit) =>
            app.Viewer is { } viewer ? viewer.Change(file => Write(file.Document, edit(PdfBookmarkReader.Read(file.Document)))) : Task.CompletedTask;

        // Services/PdfEngineIntegration.ReplaceBookmarks, on the bytes instead of a file.
        internal static byte[] Write(PdfDocument document, IReadOnlyList<PdfBookmarkInfo> bookmarks)
        {
            var editor = new PdfIncrementalPageEditor(document).ClearBookmarks();
            Add(bookmarks, 0);
            return editor.Build();

            void Add(IReadOnlyList<PdfBookmarkInfo> items, int level)
            {
                foreach (var item in items)
                {
                    var options = new PdfBookmarkOptions { Style = item.Style, Color = item.Color, IsOpen = item.IsOpen, Destination = item.Destination ?? PdfDestination.FitPage() };
                    if (item.NamedDestination is not null) editor.AddNamedDestinationBookmark(item.Title, item.NamedDestination, level, options);
                    else if (item.DestinationPageIndex.HasValue) editor.AddBookmark(item.Title, item.DestinationPageIndex.Value, level, options);
                    else throw new NotSupportedException($"Bookmark '{item.Title}' has no local page or named destination.");
                    Add(item.Children, level + 1);
                }
            }
        }

        private static (int, int) Id(PdfBookmarkInfo item) => (item.ObjectNumber, item.Generation);

        private static int Count(PdfBookmarkInfo item) => 1 + item.Children.Sum(Count);

        private static IReadOnlyList<PdfBookmarkInfo> Transform(IReadOnlyList<PdfBookmarkInfo> items, (int, int) id, Func<PdfBookmarkInfo, PdfBookmarkInfo> change) =>
            [.. items.Select(b => Id(b) == id ? change(b) : b with { Children = Transform(b.Children, id, change) })];

        private static IReadOnlyList<PdfBookmarkInfo> Remove(IReadOnlyList<PdfBookmarkInfo> items, (int, int) id) =>
            [.. items.Where(b => Id(b) != id).Select(b => b with { Children = Remove(b.Children, id) })];

        private static IReadOnlyList<PdfBookmarkInfo> Move(IReadOnlyList<PdfBookmarkInfo> items, (int, int) id, int by)
        {
            var result = items.ToList();
            int index = result.FindIndex(b => Id(b) == id);
            if (index < 0) return [.. result.Select(b => b with { Children = Move(b.Children, id, by) })];
            int to = index + by;
            if (to >= 0 && to < result.Count) (result[index], result[to]) = (result[to], result[index]);
            return result;
        }

        private static (int Index, int Count) Position(IReadOnlyList<PdfBookmarkInfo> items, (int, int) id)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (Id(items[i]) == id) return (i, items.Count);
                var nested = Position(items[i].Children, id);
                if (nested.Index >= 0) return nested;
            }
            return (-1, 0);
        }
    }
}
