using System.Globalization;
using System.Text.RegularExpressions;
using KillerPdf.Engine.Documents;

namespace KillerPDF.Services;

/// <summary>A comment as its reader sees it. Text that runs over a page break is highlighted on each page, and a
/// PDF has no link between marks on different pages, so the highlights are joined by the names they were saved
/// with: the comment's own, then the same with -2, -3 and so on (#573).</summary>
/// <param name="Thread">The first part, with the replies to every part.</param>
/// <param name="Parts">The comment's marks in page order. Most comments have one.</param>
internal sealed partial record CommentParts(PdfCommentThread Thread, IReadOnlyList<PdfCommentInfo> Parts)
{
    [GeneratedRegex("^(killerpdf-[0-9a-f]{32})(?:-([0-9]{1,6}))?$")]
    private static partial Regex PartName { get; }

    /// <summary>The comments in the order they were read, each once. Highlights that no longer say the same, or
    /// that a duplicated page holds twice, stay apart, so a change to one never overwrites another.</summary>
    internal static IReadOnlyList<CommentParts> Join(IReadOnlyList<PdfCommentThread> threads)
    {
        var joined = new Dictionary<PdfCommentThread, PdfCommentThread[]>(ReferenceEqualityComparer.Instance);
        foreach (var comment in threads.Select(thread => (Thread: thread, Name: PartName.Match(thread.Comment.Name ?? "")))
            .Where(item => item.Name.Success && item.Thread.Comment.Subtype == "Highlight")
            .GroupBy(item => item.Name.Groups[1].Value))
        {
            var parts = comment.Select(item => (item.Thread, Number: item.Name.Groups[2] is { Success: true } number
                ? int.Parse(number.Value, CultureInfo.InvariantCulture) : 1)).OrderBy(part => part.Number).ToArray();
            if (parts.Length < 2 || parts.DistinctBy(part => part.Number).Count() != parts.Length
                || parts.DistinctBy(part => part.Thread.Comment.PageIndex).Count() != parts.Length
                || parts.Any(part => part.Thread.Comment.Contents != parts[0].Thread.Comment.Contents)) continue;
            PdfCommentThread[] marks = [.. parts.Select(part => part.Thread)];
            foreach (PdfCommentThread mark in marks) joined[mark] = marks;
        }

        var comments = new List<CommentParts>();
        foreach (PdfCommentThread thread in threads)
        {
            if (!joined.TryGetValue(thread, out PdfCommentThread[]? marks))
                comments.Add(new CommentParts(thread, [thread.Comment]));
            // Listed where its first mark in the document stands.
            else if (ReferenceEquals(thread, threads.First(marks.Contains)))
                comments.Add(new CommentParts(marks[0] with { Replies = [.. marks.SelectMany(mark => mark.Replies)] },
                    [.. marks.Select(mark => mark.Comment)]));
        }
        return comments;
    }

    /// <summary>Every mark of the comment this one is part of, or the mark alone.</summary>
    internal static IReadOnlyList<PdfCommentInfo> Of(IReadOnlyList<PdfCommentThread> threads, PdfCommentInfo mark) =>
        Join(threads).FirstOrDefault(comment => comment.Has(mark))?.Parts ?? [mark];

    internal bool Has(PdfCommentInfo mark) => Parts.Any(part => Same(part, mark));

    internal static bool Same(PdfCommentInfo one, PdfCommentInfo other) =>
        one.PageIndex == other.PageIndex && one.AnnotationIndex == other.AnnotationIndex;
}
