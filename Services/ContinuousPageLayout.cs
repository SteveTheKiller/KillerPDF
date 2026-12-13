namespace KillerPDF.Services;

internal sealed record ContinuousPageSlot(int Row, int Column, double Left, double Top, double Height);

internal static class ContinuousPageLayout
{
    internal static IReadOnlyList<ContinuousPageSlot> Create(
        IReadOnlyList<double> heights, double pageWidth, bool twoPage, bool book, double gap = 12)
    {
        var slots = new List<ContinuousPageSlot>();
        double top = 0;
        int columns = twoPage ? 2 : 1;
        for (int page = 0, row = 0; page < heights.Count; row++)
        {
            if (twoPage && book && page == 0)
            {
                slots.Add(new(row, 0, (pageWidth + gap) / 2, top, heights[page]));
                top += heights[page++] + gap;
                continue;
            }
            double height = 0;
            for (int column = 0; column < columns && page < heights.Count; column++, page++)
            {
                slots.Add(new(row, column, column * (pageWidth + gap), top, heights[page]));
                height = Math.Max(height, heights[page]);
            }
            top += height + gap;
        }
        return slots;
    }

    /// <summary>The scroll offset that keeps a reader as far down the same page after the pages changed size. The
    /// offsets and page tops are in page units, without the zoom.</summary>
    internal static double KeepPlace(double offset, IReadOnlyList<double> topsBefore, IReadOnlyList<double> topsAfter)
    {
        if (topsBefore.Count == 0 || topsAfter.Count == 0) return offset;
        int page = 0;
        while (page + 1 < topsBefore.Count && topsBefore[page + 1] <= offset) page++;
        double down = offset - topsBefore[page];
        page = Math.Min(page, topsAfter.Count - 1);
        double kept = topsAfter[page] + down;
        // A page that got shorter ends where the next one starts.
        return page + 1 < topsAfter.Count ? Math.Min(kept, topsAfter[page + 1]) : kept;
    }
}
