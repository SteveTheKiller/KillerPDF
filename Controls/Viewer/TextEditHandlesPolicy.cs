namespace KillerPDF.Controls
{
    /// <summary>
    /// Decides whether the box being typed in gets the corner handles that resize it mid-edit. An edit of the page's
    /// own text rewrites that line where it was, at its own size, so a resize would only snap back on commit; that
    /// edit gets no handles (issue 556). A text box keeps them.
    /// </summary>
    internal static class TextEditHandlesPolicy
    {
        /// <summary>True when the edit box offers resize handles. <paramref name="rewritesPageLine"/> is true for an
        /// edit of the page's own text, which the commit rewrites in place.</summary>
        internal static bool OffersResize(bool rewritesPageLine) => !rewritesPageLine;
    }
}
