using Avalonia;
using Avalonia.Controls;

namespace KillerPDF.Screens
{
    /// <summary>Lays the pages out in rows of a given number, each row in the middle of the widest one. One
    /// a row is the pages one under the other. Pages that are not shown take no room.</summary>
    internal sealed class PagesPanel : Panel
    {
        internal int Columns { get; set; } = 1;
        internal double Gap { get; set; }

        /// <summary>As a book: the first page, the cover, has a row of its own, so the pages after it face
        /// each other as they do in print.</summary>
        internal bool Book { get; set; }

        private IEnumerable<List<Control>> Rows()
        {
            var row = new List<Control>();
            bool first = true;
            foreach (var child in Children)
            {
                if (!child.IsVisible) continue;
                row.Add(child);
                if (row.Count == Math.Max(1, Columns) || (first && Book && Columns > 1)) { yield return row; row = []; }
                first = false;
            }
            if (row.Count > 0) yield return row;
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            double width = 0, height = 0;
            int count = 0;
            foreach (var row in Rows())
            {
                foreach (var child in row) child.Measure(Size.Infinity);
                width = Math.Max(width, row.Sum(c => c.DesiredSize.Width) + Gap * (row.Count - 1));
                height += row.Max(c => c.DesiredSize.Height);
                count++;
            }
            return new(width, height + Gap * Math.Max(0, count - 1));
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            double y = 0;
            foreach (var row in Rows())
            {
                double tall = row.Max(c => c.DesiredSize.Height);
                double x = (finalSize.Width - (row.Sum(c => c.DesiredSize.Width) + Gap * (row.Count - 1))) / 2;
                foreach (var child in row)
                {
                    child.Arrange(new Rect(x, y + (tall - child.DesiredSize.Height) / 2, child.DesiredSize.Width, child.DesiredSize.Height));
                    x += child.DesiredSize.Width + Gap;
                }
                y += tall + Gap;
            }
            return finalSize;
        }
    }
}
