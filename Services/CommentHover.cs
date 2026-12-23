using KillerPdf.Engine.Documents;

namespace KillerPDF.Services;

/// <summary>What a comment says when the pointer rests on it on the page (#573): its author, its text and each reply
/// as "author: text". A reply's own mark, or another page's part of a comment over a page break, shows the whole
/// comment it belongs to.</summary>
internal static class CommentHover
{
    internal static string? Text(IReadOnlyList<PdfCommentThread> threads, PdfCommentInfo hit)
    {
        PdfCommentThread thread = CommentParts.Join(threads).FirstOrDefault(comment => comment.Has(hit) || Holds(comment.Thread, hit))?.Thread
            ?? new PdfCommentThread(hit, []);
        var lines = new List<string>();
        string own = Clean(thread.Comment.Contents);
        var replies = new List<string>();
        Replies(thread, replies);
        if (own.Length == 0 && replies.Count == 0) return null;
        if (Clean(thread.Comment.Author) is { Length: > 0 } author) lines.Add(author);
        if (own.Length > 0) lines.Add(own);
        if (replies.Count > 0)
        {
            if (lines.Count > 0) lines.Add("");
            lines.AddRange(replies);
        }
        return string.Join("\n", lines);
    }

    private static bool Holds(PdfCommentThread thread, PdfCommentInfo hit) =>
        thread.Replies.Any(reply => CommentParts.Same(reply.Comment, hit) || Holds(reply, hit));

    // Replies in the order they were made, a reply to a reply after the one it answers.
    private static void Replies(PdfCommentThread thread, List<string> lines)
    {
        foreach (PdfCommentThread reply in thread.Replies)
        {
            if (Clean(reply.Comment.Contents) is { Length: > 0 } text)
            {
                string author = Clean(reply.Comment.Author);
                // Nothing but an empty line tells a reply without an author from the one above it.
                if (author.Length == 0 && lines.Count > 0) lines.Add("");
                lines.Add(author.Length > 0 ? author + ": " + text : text);
            }
            Replies(reply, lines);
        }
    }

    // Each line trimmed and empty ones dropped, so a note saved with stray spaces or Windows line ends reads cleanly.
    private static string Clean(string? text) =>
        string.Join("\n", (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split('\n')
            .Select(line => line.Trim()).Where(line => line.Length > 0));
}
