using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.VisualTree;

namespace KillerPDF.Screens
{
    /// <summary>Something that scrolls, with a shadow at an edge for as long as there is more behind it, as in
    /// the Windows app (ScrollTopCue and ScrollBottomCue in Controls/Controls.xaml). It comes in with the first
    /// pixels and never pops. 98SE has none.</summary>
    internal sealed class Scroller : ScrollViewer
    {
        private readonly Border _top, _bottom;

        /// <param name="inside">What scrolls. It can be given later, as Content.</param>
        /// <param name="over">How far it reaches over the space around it, so that the shadow is at the edge of
        /// the card and not inside it. What scrolls stays where it was.</param>
        /// <param name="corners">The card's corners, where it reaches them.</param>
        internal Scroller(Control? inside = null, Thickness over = default, CornerRadius corners = default)
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
            Margin = new(-over.Left, -over.Top, -over.Right, -over.Bottom);
            Room = over.Top + over.Bottom;
            Content = over == default ? inside : new Border { Padding = over, Child = inside };
            _top = Shadow(24, VerticalAlignment.Top, new(corners.TopLeft, corners.TopRight, 0, 0), (0x80, 0), (0x38, 0.35), (0, 1));
            _bottom = Shadow(28, VerticalAlignment.Bottom, new(0, 0, corners.BottomRight, corners.BottomLeft), (0, 0), (0x38, 0.65), (0x80, 1));
        }

        protected override Type StyleKeyOverride => typeof(ScrollViewer);

        /// <summary>The height inside of it that is empty.</summary>
        internal double Room { get; }

        internal double ShadowAbove => _top.Opacity;
        internal double ShadowBelow => _bottom.Opacity;

        private static Border Shadow(double height, VerticalAlignment at, CornerRadius corners, params (byte Strength, double Offset)[] stops) => new()
        {
            Height = height, VerticalAlignment = at, CornerRadius = corners, IsHitTestVisible = false, Opacity = 0, ZIndex = 99,
            Background = new ImmutableLinearGradientBrush([.. stops.Select(s => new ImmutableGradientStop(s.Offset, Color.FromArgb(s.Strength, 0, 0, 0)))],
                startPoint: new(0, 0, RelativeUnit.Relative), endPoint: new(0, 1, RelativeUnit.Relative)),
        };

        protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
        {
            base.OnApplyTemplate(e);
            if (e.NameScope.Find<ScrollContentPresenter>("PART_ContentPresenter")?.Parent is not Panel around) return;
            foreach (var shadow in new[] { _top, _bottom })
            {
                (shadow.Parent as Panel)?.Children.Remove(shadow);
                around.Children.Add(shadow);
            }
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (_bottom == null || change.Property != OffsetProperty && change.Property != ExtentProperty && change.Property != ViewportProperty) return;
            bool none = this.FindAncestorOfType<AppView>()?.Kit.P.Theme == "98SE";
            double At(double more, Border shadow) => none ? 0 : Math.Clamp(more / shadow.Height, 0, 1);
            _top.Opacity = At(Offset.Y, _top);
            _bottom.Opacity = At(Extent.Height - Viewport.Height - Offset.Y, _bottom);
        }
    }
}
