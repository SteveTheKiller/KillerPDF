// The tab that follows the mouse from one pane to the other: a picture of the real one, as Controls/TabDragPreview.cs draws it.
namespace KillerPDF.Controls;

public sealed class TabDragPreview : Avalonia.Controls.Control
{
    public static readonly StyledProperty<Avalonia.Controls.Control?> SourceProperty = AvaloniaProperty.Register<TabDragPreview, Avalonia.Controls.Control?>(nameof(Source));
    static TabDragPreview() { AffectsMeasure<TabDragPreview>(SourceProperty); AffectsRender<TabDragPreview>(SourceProperty); }
    public Avalonia.Controls.Control? Source { get => GetValue(SourceProperty); set => SetValue(SourceProperty, value); }

    protected override Size MeasureOverride(Size availableSize) => Source?.Bounds.Size ?? default;

    public override void Render(Avalonia.Media.DrawingContext context)
    {
        if (Source is not { } tab || Bounds.Width <= 0 || Bounds.Height <= 0) return;
        context.FillRectangle(new VisualBrush(tab) { SourceRect = new RelativeRect(new Rect(tab.Bounds.Size), RelativeUnit.Absolute), Stretch = Stretch.Fill }, new Rect(Bounds.Size));
    }
}
