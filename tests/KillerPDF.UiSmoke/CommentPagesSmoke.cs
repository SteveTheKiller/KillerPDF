using System.Collections;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using KillerPdf.Engine.Authoring;
using static DocumentStateSmoke;

// A comment on text that runs over a page break is two highlights in the PDF and one comment in the app.
internal static class CommentPagesSmoke
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    internal static int Run(Window owner, string folder)
    {
        string path = Path.Combine(folder, "comment-pages.pdf"), name = "killerpdf-" + Guid.NewGuid().ToString("N");
        var yellow = new PdfRgbColor(1, 1, 0);
        File.WriteAllBytes(path, new PdfDocumentBuilder().AddBlankPage(612, 792).AddBlankPage(612, 792).Build());
        Assembly app = owner.GetType().Assembly;
        object Make(string type, params object?[] values) => app.GetType("KillerPDF.Services." + type, true)!
            .GetConstructors(Any).OrderByDescending(made => made.GetParameters().Length).First().Invoke(values);
        Array List(string type, params object[] items)
        {
            Array list = Array.CreateInstance(app.GetType("KillerPDF.Services." + type, true)!, items.Length);
            for (int index = 0; index < items.Length; index++) list.SetValue(items[index], index);
            return list;
        }
        object Target(int page, double bottom) => Make("CommentTarget", page,
            new[] { new KillerPdf.Engine.Documents.PdfContentBounds(72, bottom, 260, bottom + 14) }, yellow, 0.35);
        object additions = app.GetType("KillerPDF.Services.CommentTarget", true)!.GetMethod("Comment", Any)!
            .Invoke(null, [List("CommentTarget", Target(0, 60), Target(1, 700)), "Is this still right?", name])!;
        app.GetType("KillerPDF.Services.PdfEngineIntegration", true)!.GetMethod("ApplyCommentEdits", Any)!
            .Invoke(null, [path, List("CommentEdit", [.. ((IEnumerable)additions).Cast<object>()]), "Reviewer"]);

        owner.GetType().GetMethod("OpenFromExternal", BindingFlags.Public | BindingFlags.Instance)!.Invoke(owner, [path]);
        Wait(() => ((ListBox)owner.FindName("PageList")).Items.Count == 2, "comment pages sidebar");
        object threads = owner.GetType().GetMethod("ReadCommentThreads", Any)!.Invoke(owner, null)!;
        var dialog = (Window)Activator.CreateInstance(app.GetType("KillerPDF.Controls.CommentsDialog", true)!, Any, null,
            [owner, threads, 0, "Reviewer", (Action<int>)(_ => { })], null)!;
        dialog.Show();
        try
        {
            Pump();
            AccessibilityReviewSmoke.Capture(dialog, Path.Combine(folder, "comments.png"));
            ListBox list = Descendants<ListBox>(dialog).Single();
            string rows = string.Join(" | ", Descendants<TextBlock>(list).Select(text => text.Text));
            Console.WriteLine("Comments window: " + rows);
            if (list.Items.Count != 1) throw new InvalidOperationException($"The comment is listed {list.Items.Count} times.");
            if (!rows.Contains("1, 2", StringComparison.Ordinal)) throw new InvalidOperationException("The row does not name both pages: " + rows);
        }
        finally { dialog.Close(); }
        Console.WriteLine("PASS comment pages: a comment over a page break is one row that names both pages.");
        return 0;
    }
}
