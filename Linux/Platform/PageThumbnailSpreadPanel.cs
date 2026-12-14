// Two pages to a row in the page list. Which page goes where and how tall the rows not drawn yet are guessed to be come from
// Controls/PageThumbnailSpreadPanel.cs. Making the rows in view is this toolkit's own: the panel is as tall as the whole list,
// and the scroll viewer around it says which part of it shows.
using Avalonia.Input;
using Avalonia.Layout;

namespace KillerPDF.Controls;

internal sealed partial class PageThumbnailSpreadPanel : Avalonia.Controls.VirtualizingPanel
{
    private readonly SortedDictionary<int, Avalonia.Controls.Control> _shown = [];
    private Rect _view;
    private int _wantedRow = -1;

    public bool FirstPageAlone { get; init; }

    public PageThumbnailSpreadPanel() => EffectiveViewportChanged += (_, e) =>
    {
        Rect view = e.EffectiveViewport.Intersect(new(Bounds.Size));
        if (view == _view) return;
        _view = view;
        InvalidateMeasure();
    };

    protected override void OnItemsChanged(IReadOnlyList<object?> items, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        base.OnItemsChanged(items, e);
        foreach (int page in _shown.Keys.ToArray()) Drop(page);
        ClearRowHeights();
        InvalidateMeasure();
    }

    protected override Size MeasureOverride(Size available)
    {
        if (Items.Count == 0) return default;
        if (_width != available.Width) { ClearRowHeights(); _width = available.Width; }
        int first, last;
        // The rows just measured can turn out shorter than guessed, which lets more of them in.
        do
        {
            first = Math.Max(0, RowAt(_view.Top) - 1);
            last = Math.Min(RowCount - 1, RowAt(_view.Bottom) + 1);
            for (int row = first; row <= last; row++) MeasureRow(row);
        } while (Math.Min(RowCount - 1, RowAt(_view.Bottom) + 1) > last || Math.Max(0, RowAt(_view.Top) - 1) < first);
        foreach (int page in _shown.Keys.Where(page => (RowFor(page) < first || RowFor(page) > last) && RowFor(page) != _wantedRow).ToArray()) Drop(page);
        return new(_width, RowTop(RowCount));
    }

    private void MeasureRow(int row)
    {
        double height = 1;
        for (int page = FirstIndex(row); page < Math.Min(Items.Count, EndIndex(row)); page++)
        {
            var container = Show(page);
            container.Measure(new(_width / 2, double.PositiveInfinity));
            height = Math.Max(height, container.DesiredSize.Height);
        }
        SetRowHeight(row, height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        foreach (var (page, container) in _shown)
        {
            int row = RowFor(page);
            double x = FirstPageAlone && page == 0 ? final.Width / 4 : (page - FirstIndex(row)) * final.Width / 2;
            container.Arrange(new(x, RowTop(row), final.Width / 2, RowTop(row + 1) - RowTop(row)));
        }
        return final;
    }

    private Avalonia.Controls.Control Show(int page)
    {
        if (_shown.TryGetValue(page, out var there)) return there;
        object? item = Items[page];
        ItemContainerGenerator!.NeedsContainer(item, page, out object? key);
        var container = ItemContainerGenerator.CreateContainer(item, page, key);
        ItemContainerGenerator.PrepareItemContainer(container, item, page);
        AddInternalChild(container);
        ItemContainerGenerator.ItemContainerPrepared(container, item, page);
        return _shown[page] = container;
    }

    private void Drop(int page)
    {
        if (!_shown.Remove(page, out var container)) return;
        ItemContainerGenerator!.ClearItemContainer(container);
        RemoveInternalChild(container);
    }

    protected override Avalonia.Controls.Control? ScrollIntoView(int index)
    {
        if (index < 0 || index >= Items.Count || _width <= 0) return null;
        _wantedRow = RowFor(index);   // kept while it is out of view, so it has a place to scroll to
        MeasureRow(_wantedRow);
        InvalidateMeasure();
        InvalidateArrange();
        UpdateLayout();
        var container = Show(index);
        container.BringIntoView();
        UpdateLayout();
        _wantedRow = -1;
        return container;
    }

    protected override Avalonia.Controls.Control? ContainerFromIndex(int index) => _shown.GetValueOrDefault(index);
    protected override int IndexFromContainer(Avalonia.Controls.Control container)
    {
        foreach (var (page, shown) in _shown) if (ReferenceEquals(shown, container)) return page;
        return -1;
    }
    protected override IEnumerable<Avalonia.Controls.Control> GetRealizedContainers() => _shown.Values;

    protected override IInputElement? GetControl(NavigationDirection direction, IInputElement? from, bool wrap)
    {
        int at = from is Avalonia.Controls.Control control ? IndexFromContainer(control) : -1;
        int to = direction switch
        {
            NavigationDirection.First => 0, NavigationDirection.Last => Items.Count - 1,
            NavigationDirection.Next or NavigationDirection.Right => at + 1, NavigationDirection.Previous or NavigationDirection.Left => at - 1,
            NavigationDirection.Up => at - 2, NavigationDirection.Down => at + 2, _ => at,
        };
        return to < 0 || to >= Items.Count ? null : ScrollIntoView(to);
    }
}
