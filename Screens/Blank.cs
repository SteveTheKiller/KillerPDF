using Avalonia.Controls;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;

namespace KillerPDF.Screens
{
    /// <summary>A new document of one blank page, in no file until it is saved.</summary>
    internal sealed class BlankPage : Page
    {
        // Sizes in points, upright.
        private static readonly (string Name, double Width, double Height)[] Papers =
            [("Paper_Letter", 612, 792), ("Paper_Legal", 612, 1008), ("A4", 595.28, 841.89), ("A5", 419.53, 595.28)];
        private int _paper;
        private bool _sideways;

        internal BlankPage(AppView app) : base(app)
        {
            // Letter where the region measures in inches, A4 everywhere else.
            _paper = App.Host.Region.Name is "en-US" or "en-CA" or "es-MX" or "fr-CA" ? 0 : 2;
            var body = new StackPanel
            {
                Children =
                {
                    Pick(W.Short("Print_Paper"), () => Paper(_paper),
                        () => Papers.Select((_, i) => (Paper(i), i == _paper, (Action)(() => _paper = i)))),
                    Pick(W.Short("Print_Orientation"), () => W[_sideways ? "Print_Landscape" : "Print_Portrait"],
                        () => [(W["Print_Portrait"], !_sideways, () => _sideways = false), (W["Print_Landscape"], _sideways, () => _sideways = true)]),
                },
            };
            Child = Titled(W["KS_NewBlank"], body, K.Act("tick", W["Lbl_New"], () => _ = Make()));
        }

        /// <summary>Done when the new document is open.</summary>
        internal Task Making { get; private set; } = Task.CompletedTask;

        private string Paper(int i) => Papers[i].Name.StartsWith("Paper_", StringComparison.Ordinal) ? W[Papers[i].Name] : Papers[i].Name;

        internal static byte[] Make(double width, double height)
        {
            var builder = new PdfDocumentBuilder();
            builder.AddPage(width, height, new PdfContentStreamBuilder());
            return builder.Build();
        }

        private Task Make()
        {
            var (_, w, h) = Papers[_paper];
            if (_sideways) (w, h) = (h, w);
            App.Close(this);
            return Making = App.Made(W["Untitled"] + ".pdf", Make(w, h));
        }
    }

    /// <summary>Clear All Annotations: every mark taken off every page at once, as one step to undo. Form
    /// fields and links are part of the document, not marks, and stay.</summary>
    internal static class Clearing
    {
        private static bool IsMark(PdfCommentInfo mark) => mark.Subtype is not ("Widget" or "Link" or "Popup");

        internal static IReadOnlyList<PdfCommentInfo> Marks(PdfFile file)
        {
            try { return [.. PdfCommentReader.Read(file.Document, includeMarkupWithoutText: true).Where(IsMark)]; }
            catch (Exception ex) when (ex is not OutOfMemoryException) { return []; }
        }

        internal static Task All(AppView app)
        {
            if (app.Viewer is not { } viewer || app.Reading is not { } reading) return Task.CompletedTask;
            int count = Marks(reading.File).Count;
            if (count == 0) { app.Toast(app.Kit.W["St_NoAnnotationsToClear"]); return Task.CompletedTask; }
            return Run(app, viewer, count);
        }

        private static async Task Run(AppView app, DocumentView viewer, int count)
        {
            // The last on each page first, so the places of the others stay the same.
            await viewer.Change(file => Screens.Marks.Remove(file, [.. Marks(file).OrderBy(m => m.PageIndex).ThenByDescending(m => m.AnnotationIndex)]));
            app.Toast(app.Kit.W.Of("St_ClearedAll", count));
        }
    }
}
