using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;

namespace KillerPDF.Services;

/// <summary>One change made in the Comments window (#288), applied when the user saves.</summary>
internal abstract record CommentEdit;

/// <summary>New review text for a comment already in the PDF. Empty text clears it.</summary>
internal sealed record CommentTextEdit(PdfCommentInfo Comment, string Contents) : CommentEdit;

/// <summary>Removes a comment already in the PDF, with the annotation that carries it.</summary>
internal sealed record CommentRemoval(PdfCommentInfo Comment) : CommentEdit
{
    /// <summary>Removes the comment or reply a mark belongs to: every part of it, with the replies.</summary>
    internal static IReadOnlyList<CommentEdit> Whole(IReadOnlyList<PdfCommentThread> threads, PdfCommentInfo mark)
    {
        foreach (CommentParts comment in CommentParts.Join(threads))
        {
            if (comment.Has(mark))
                return [.. comment.Parts.Concat(comment.Thread.Replies.SelectMany(All)).Select(part => new CommentRemoval(part))];
            if (comment.Thread.Replies.Select(Find).FirstOrDefault(found => found is not null) is { } reply)
                return [.. All(reply).Select(part => new CommentRemoval(part))];
        }
        return [];

        PdfCommentThread? Find(PdfCommentThread thread) => CommentParts.Same(thread.Comment, mark) ? thread
            : thread.Replies.Select(Find).FirstOrDefault(found => found is not null);
        static IEnumerable<PdfCommentInfo> All(PdfCommentThread thread) =>
            thread.Replies.SelectMany(All).Prepend(thread.Comment);
    }
}

/// <summary>
/// A new note. <paramref name="ReplyTo"/> is the /NM name of the comment it answers, which may be
/// another new note added earlier in the same save. <paramref name="X"/> and <paramref name="Y"/>
/// are PDF points; null puts the note at the page's top left.
/// </summary>
internal sealed record CommentAddition(int PageIndex, string Contents, string Name, string? ReplyTo,
    double? X = null, double? Y = null) : CommentEdit
{
    /// <summary>The lines of text the comment is about (#573), in the page's own points. The comment is then a
    /// highlight over them instead of a note.</summary>
    public IReadOnlyList<PdfContentBounds>? Lines { get; init; }
    /// <summary>The highlight's color, or null for yellow.</summary>
    public PdfRgbColor? Color { get; init; }
    /// <summary>The highlight's opacity.</summary>
    public double Opacity { get; init; } = 0.35;
}

/// <summary>Text selected on one page for a comment, in the page's own points.</summary>
internal sealed record CommentTarget(int PageIndex, IReadOnlyList<PdfContentBounds> Lines, PdfRgbColor Color, double Opacity)
{
    /// <summary>A comment on the text. Text that runs over a page break is highlighted on each page, and every
    /// highlight carries the comment, because one without text could not be found or removed again. The first
    /// has the name that replies answer to.</summary>
    internal static IEnumerable<CommentAddition> Comment(IReadOnlyList<CommentTarget> text, string contents, string name) =>
        text.Select((target, index) => new CommentAddition(target.PageIndex, contents,
            index == 0 ? name : $"{name}-{index + 1}", null)
        {
            Lines = target.Lines, Color = target.Color, Opacity = target.Opacity
        });
}
