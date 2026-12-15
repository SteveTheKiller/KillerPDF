// A row of the scan review list, the same as RowTemplate and WordImage in Controls/ScanTextReviewDialog.cs. Those make it from a
// template tree that only WPF has.
using Avalonia.Controls.Templates;

namespace KillerPDF.Controls;

internal sealed partial class ScanTextReviewDialog
{
    /// <summary>The check box, the word as scanned and the word as text, with the recognized word underneath. The values are bound,
    /// because the list gives a row that scrolled away to the next word.</summary>
    private static IDataTemplate RowTemplate() => new FuncDataTemplate<Row>((_, _) =>
    {
        var grid = new Grid { Margin = new Thickness(2, 3, 2, 3) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var box = UiKit.CheckBox("");
        box.VerticalAlignment = VerticalAlignment.Center;
        box.Bind(Avalonia.Controls.Primitives.ToggleButton.IsCheckedProperty, new Avalonia.Data.Binding(nameof(Row.UseText)) { Mode = Avalonia.Data.BindingMode.TwoWay });
        // The box has no text of its own, so a screen reader names it by the word and page it decides.
        box.Bind(Avalonia.Automation.AutomationProperties.NameProperty, new Avalonia.Data.Binding(nameof(Row.Label)));
        grid.Children.Add(box);
        grid.Children.Add(WordImage(nameof(Row.ScanImage), 1));
        grid.Children.Add(WordImage(nameof(Row.TextImage), 2));

        var label = new TextBlock { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Right, FontSize = 10, FontFamily = UiKit.MonoFont };
        Grid.SetColumn(label, 1);
        Grid.SetColumnSpan(label, 2);
        label.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
        label.Bind(TextBlock.TextProperty, new Avalonia.Data.Binding(nameof(Row.Label)));
        grid.Children.Add(label);
        return grid;
    }, supportsRecycling: true);

    private static Border WordImage(string property, int column)
    {
        var image = new Avalonia.Controls.Image { Stretch = Stretch.Uniform, StretchDirection = Avalonia.Media.StretchDirection.DownOnly, MaxHeight = 44 };
        Avalonia.Media.RenderOptions.SetBitmapInterpolationMode(image, Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality);
        image.Bind(Image.SourceProperty, new Avalonia.Data.Binding(property));
        var frame = new Border { Background = Brushes.White, Padding = new Thickness(4, 2, 4, 2), Margin = new Thickness(0, 0, 8, 12), HorizontalAlignment = HorizontalAlignment.Left, Child = image };
        Grid.SetColumn(frame, column);
        return frame;
    }
}
