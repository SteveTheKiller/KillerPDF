namespace KillerPDF.Services
{
    // Issue #542: the Sign card's text stamp list was capped at 170, so a fourth stamp was already cut off with plenty
    // of window below. The list now reaches down to the bottom of the document area, and opens with the stamp used
    // last in view.
    internal static class TextStampListLayout
    {
        /// <summary>The list never gets shorter than the height it had when it was fixed.</summary>
        internal const double ShortestList = 170;

        // The same gap the card keeps from the top of the document area by default.
        private const double BottomGap = 4;

        /// <summary>
        /// The tallest the list may be: everything below the card's top except the rest of the card, in whole rows. The
        /// card's height includes the list's current height, which is taken back out first. Whole rows keep a stamp from
        /// being cut in half at the top of the list, under the heading, when it opens scrolled to the stamp used last.
        /// </summary>
        internal static double ListHeight(double boundsHeight, double cardTop, double cardHeight, double listHeight,
            double rowHeight)
        {
            double room = boundsHeight - cardTop - (cardHeight - listHeight) - BottomGap;
            if (!double.IsFinite(room)) return ShortestList;
            if (double.IsFinite(rowHeight) && rowHeight > 0) room = Math.Floor(room / rowHeight) * rowHeight;
            return Math.Max(ShortestList, Math.Floor(room));
        }

        /// <summary>
        /// Where the list opens: at the top while the stamp is already in full view, else with that stamp at the top,
        /// stopping at the end of the list.
        /// </summary>
        internal static double OpeningOffset(int index, IReadOnlyList<double> rowTops, double rowHeight, double viewport)
        {
            if (index < 0 || index >= rowTops.Count) return 0;
            double top = rowTops[index];
            if (top + rowHeight <= viewport) return 0;
            double end = rowTops[^1] + rowHeight;
            return Math.Max(0, Math.Min(top, end - viewport));
        }

        internal static int IndexOf(IReadOnlyList<TextStampTemplate> templates, string? id)
        {
            if (string.IsNullOrEmpty(id)) return -1;
            for (int i = 0; i < templates.Count; i++)
                if (templates[i].Id == id) return i;
            return -1;
        }
    }
}
