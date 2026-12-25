// The page list as a column, as a top or bottom strip, and with two pages side by side. When it is which comes from
// Shell/SidebarLayout.cs; the templates and panels are this toolkit's own.
using Avalonia.Controls.Templates;
using KillerPDF.Controls;
using KillerPDF.Services;

namespace KillerPDF.Shell;

public sealed partial class MainWindow
{
    private IDataTemplate? _pageColumnTemplate, _pageStripTemplate;
    private (bool Strip, bool Paired, bool Book) _pageListLayout;

    private void WirePageList()
    {
        // The row's own color for a picked page stands over this one, because it comes after it.
        PageList.Styles.Insert(0, new Avalonia.Styling.Style(x => Avalonia.Styling.Selectors.Class(Avalonia.Styling.Selectors.OfType<Avalonia.Controls.TextBlock>(x), "strip-label"))
        {
            Setters = { new Avalonia.Styling.Setter(Avalonia.Controls.TextBlock.ForegroundProperty, new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("MutedTextBrush")) },
        });
        PageList.ContainerPrepared += (_, e) => SpacePage(e.Container, e.Index);
        PageList.ContainerIndexChanged += (_, e) => SpacePage(e.Container, e.NewIndex);
        WirePageDrag();
    }

    private void ApplyPageThumbnailLayout()
    {
        _pageColumnTemplate ??= PageList.ItemTemplate;
        // Two-page thumbnails can be dragged about twice as wide as one column.
        if (_sidebarPanel == SidebarPanel.Pages && !_sidebarCollapsed && !_sidebarStripLayout)
            _sidebarCol.MaxWidth = SbPx(SidebarMaxFor(SidebarPanel.Pages));
        bool paired = PairedThumbnailsActive || PairedStripActive;
        var wanted = (_sidebarStripLayout, paired, paired && PdfViewer.BookMode);
        if (_pageListLayout == wanted) return;
        _pageListLayout = wanted;
        PageList.ItemTemplate = _sidebarStripLayout
            ? _pageStripTemplate ??= new FuncDataTemplate<PageThumbnailVm>((page, _) => page == null ? null : StripThumbnail())
            : _pageColumnTemplate;
        bool strip = _sidebarStripLayout, alone = wanted.Item3;
        PageList.ItemsPanel = new FuncTemplate<Avalonia.Controls.Panel?>(() =>
            strip ? new VirtualizingStackPanel { Orientation = Orientation.Horizontal }
            : paired ? new PageThumbnailSpreadPanel { FirstPageAlone = alone } : new VirtualizingStackPanel());
        foreach (var row in PageList.GetRealizedContainers()) SpacePage(row, PageList.IndexFromContainer(row));
        if (PageList.SelectedItem is { } selected) PageList.ScrollIntoView(selected);
    }

    /// <summary>In a strip of two-page spreads the halves sit together and the usual gap falls between spreads. Two to a row leaves half
    /// the width for a page, so the side padding goes: with it, "Page 151" was cut to "Page 15".</summary>
    private void SpacePage(Avalonia.Controls.Control row, int page)
    {
        if (row is not ListBoxItem item) return;
        // A strip thumbnail shows no words a screen reader can take its name from, so every row names its page itself.
        if (!item.IsSet(Avalonia.Automation.AutomationProperties.NameProperty))
            item.Bind(Avalonia.Automation.AutomationProperties.NameProperty, new Avalonia.Data.Binding(nameof(PageThumbnailVm.Label)));
        if (PairedStripActive) item.Padding = StripPairPadding.For(page, PdfViewer.BookMode);
        else if (PairedThumbnailsActive) item.Padding = new Thickness(0, 4, 0, 4);
        else item.ClearValue(ListBoxItem.PaddingProperty);
    }

    /// <summary>The wheel on the page list, as far a notch as on Windows; the toolkit's own step is shorter. A wheel has no sideways
    /// motion to give a strip, so it scrolls that one sideways.</summary>
    private void PageList_StripWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        if (FindSidebarDescendant<ScrollViewer>(PageList) is not { } list) return;
        if (_sidebarStripLayout) list.ScrollToHorizontalOffset(list.HorizontalOffset - e.Delta);
        else list.ScrollToVerticalOffset(list.VerticalOffset - KillerFamily.Controls.WheelScroll.Step(e.Delta, System.Windows.SystemParameters.WheelScrollLines, list.ViewportHeight));
        e.Handled = true;
    }

    /// <summary>The Windows window's PageThumbStripTemplate: the strip's height is the fixed side, and the page's shape gives the width.</summary>
    private static Avalonia.Controls.Grid StripThumbnail()
    {
        var picture = new Avalonia.Controls.Image { Stretch = Avalonia.Media.Stretch.Uniform };
        picture.Bind(Avalonia.Controls.Image.SourceProperty, new Avalonia.Data.Binding(nameof(PageThumbnailVm.Thumbnail)));
        Avalonia.Media.RenderOptions.SetBitmapInterpolationMode(picture, Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality);
        var sheet = new Avalonia.Controls.Border { Name = "ThumbBorder", Background = Avalonia.Media.Brushes.White, BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center, Child = picture };
        sheet.SetResourceReference(Avalonia.Controls.Border.BorderBrushProperty, "SurfaceBrush");
        sheet.Bind(IsVisibleProperty, new Avalonia.Data.Binding(nameof(PageThumbnailVm.Thumbnail)) { Converter = Avalonia.Data.Converters.ObjectConverters.IsNotNull });
        var label = new Avalonia.Controls.TextBlock { FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0), Classes = { "strip-label" } };
        label.Bind(Avalonia.Controls.TextBlock.TextProperty, new Avalonia.Data.Binding(nameof(PageThumbnailVm.Label)));
        label.SetResourceReference(Avalonia.Controls.TextBlock.FontFamilyProperty, "BrandSansFont");
        Avalonia.Controls.Grid.SetRow(label, 1);
        return new Avalonia.Controls.Grid { Margin = new Thickness(2), RowDefinitions = new("*,Auto"), Children = { sheet, label } };
    }
}

/// <summary>A sidebar tree in a top or bottom strip: its rows flow down into columns that run left to right, at every level.</summary>
internal static class TreeStrip
{
    private static readonly FuncTemplate<Avalonia.Controls.Panel?> Columns = new(() => new ColumnFlowPanel());
    // A style belongs to one tree at a time, and every window has trees of its own.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TreeView, Avalonia.Styling.Style> Branches = new();
    private static Avalonia.Styling.Style BranchesOf(TreeView tree) => Branches.GetValue(tree, static _ => new(x => Avalonia.Styling.Selectors.OfType<Avalonia.Controls.TreeViewItem>(x))
        { Setters = { new Avalonia.Styling.Setter(Avalonia.Controls.ItemsControl.ItemsPanelProperty, Columns) } });
    internal static void Set(TreeView tree, bool strip)
    {
        tree.Tag = strip ? "strip" : null;
        tree.Styles.Remove(BranchesOf(tree));
        if (strip) { tree.ItemsPanel = Columns; tree.Styles.Add(BranchesOf(tree)); }
        else tree.ClearValue(Avalonia.Controls.ItemsControl.ItemsPanelProperty);
    }
}
