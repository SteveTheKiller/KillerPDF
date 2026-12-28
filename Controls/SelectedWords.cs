using System;

namespace KillerFamily.Controls
{
    /// <summary>
    /// Selected words are drawn over their selection, in TextSelectionTextBrush. By default WPF paints the selection over
    /// the words and ignores their color, so at 98SE's full strength they can't be read. This is for text and password
    /// boxes; WPF always paints a rich text box's selection over its words.
    /// A box that sets its own SelectionBrush and doesn't take the kit's style needs a SelectionTextBrush too, else the
    /// words turn white.
    /// </summary>
    public static class SelectedWords
    {
        /// <summary>Call once, before the first text box is made: WPF reads it once. App's constructor is the place.</summary>
        public static void DrawOverSelection() =>
            AppContext.SetSwitch("Switch.System.Windows.Controls.Text.UseAdornerForTextboxSelectionRendering", false);
    }
}
