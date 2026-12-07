namespace KillerPDF.Controls
{
    /// <summary>
    /// Decides who owns a Select-tool press that lands on page text. Flowing text selection (#127) takes the drag
    /// when the press lands on text, even over an unselected annotation such as a highlight covering the paragraph;
    /// a plain click still selects that annotation on release. A text box is different: it sits on top of the page as
    /// an object of its own, so a press on it moves it, unselected or not, instead of selecting the page text under it
    /// (issue 556). An already-selected annotation keeps the drag so click-then-drag moves it, and Shift, Ctrl and
    /// OCR region capture keep the marquee.
    /// </summary>
    internal static class SelectPressPolicy
    {
        /// <summary>True when the press may start a text selection, before the page is asked whether text is under
        /// it. <paramref name="topmostUnderPress"/> is the topmost movable annotation under the press, or null.</summary>
        internal static bool TextMayOwnPress(bool addingToSelection, bool ocrRegion, bool selectedUnderPress,
            PageAnnotation? topmostUnderPress) =>
            !ocrRegion && !addingToSelection && !selectedUnderPress && topmostUnderPress is not TextAnnotation;
    }
}
