// What KillerPDF's shared files ask of WPF beyond what KillerScan's did.
global using CheckBox = Avalonia.Controls.CheckBox;
global using DispatcherOperation = Avalonia.Threading.DispatcherOperation;
global using Ellipse = System.Windows.Shapes.Ellipse;
global using FocusNavigationDirection = System.Windows.Input.FocusNavigationDirection;
global using Geometry = Avalonia.Media.Geometry;
global using ImageBrush = Avalonia.Media.ImageBrush;
global using Line = System.Windows.Shapes.Line;
global using Matrix = Avalonia.Matrix;
global using MouseButtonEventArgs = System.Windows.Input.MouseButtonEventArgs;
global using MouseButtonState = System.Windows.Input.MouseButtonState;
global using MouseEventArgs = System.Windows.Input.MouseEventArgs;
global using MouseWheelEventArgs = System.Windows.Input.MouseWheelEventArgs;
global using Point = Avalonia.Point;
global using Polyline = Avalonia.Controls.Shapes.Polyline;
global using Polygon = Avalonia.Controls.Shapes.Polygon;
global using Rect = Avalonia.Rect;
global using Rectangle = System.Windows.Shapes.Rectangle;
global using RequestNavigateEventArgs = System.Windows.Navigation.RequestNavigateEventArgs;
global using SelectionChangedEventHandler = System.EventHandler<Avalonia.Controls.SelectionChangedEventArgs>;
global using ShapePath = System.Windows.Shapes.Path;
global using Shape = Avalonia.Controls.Shapes.Shape;
global using Size = Avalonia.Size;
global using TextDecorationCollection = Avalonia.Media.TextDecorationCollection;
global using Thickness = Avalonia.Thickness;
global using Visibility = System.Windows.Visibility;
global using Visual = Avalonia.Visual;
using System.Windows;

namespace System.Windows.Input
{
    [Flags] public enum ManipulationModes { None = 0, Translate = 3, Scale = 8 }
    public sealed class ManipulationStartingEventArgs : RoutedEventArgs { public object? ManipulationContainer { get; set; } public ManipulationModes Mode { get; set; } }
    public sealed record ManipulationDelta(Vector Scale);
    public sealed class ManipulationDeltaEventArgs(double scale, Point origin) : RoutedEventArgs { public ManipulationDelta DeltaManipulation { get; } = new(new Vector(scale, scale)); public Point ManipulationOrigin => origin; }
    public sealed class ManipulationCompletedEventArgs : RoutedEventArgs;
}
namespace KillerFamily.Compat
{
    /// <summary>A content control that takes its own clicks and speaks for itself, as a WPF one does.</summary>
    public class PeeredContent : Avalonia.Controls.ContentControl
    {
        protected override Type StyleKeyOverride => typeof(Avalonia.Controls.ContentControl);
        private protected virtual System.Windows.Automation.Peers.FrameworkElementAutomationPeer? WpfPeer() => null;
        protected sealed override Avalonia.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => WpfPeer() is { } peer ? PeerBridge.For(this, peer) : base.OnCreateAutomationPeer();
        protected virtual void OnMouseLeftButtonDown(MouseButtonEventArgs e) { }
        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) OnMouseLeftButtonDown(new(e, MouseButton.Left, e.ClickCount));
        }
    }
    /// <summary>A text box that hides what is typed, under WPF's name.</summary>
    public class PasswordBox : Avalonia.Controls.TextBox
    {
        protected override Type StyleKeyOverride => typeof(Avalonia.Controls.TextBox);
        public PasswordBox() => PasswordChar = '●';
        public string Password { get => Text ?? ""; set => Text = value; }
        public event EventHandler<RoutedEventArgs>? PasswordChanged;
        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs e) { base.OnPropertyChanged(e); if (e.Property == TextProperty) PasswordChanged?.Invoke(this, new()); }
    }
}
namespace KillerPDF.Controls
{
    /// <summary>The document area with the current tool's options bar docked over it. A floating bar that is dragged and
    /// minimized is not ported yet, so this only docks.</summary>
    public sealed class ToolOptionsDock : DockPanel
    {
        private Avalonia.Controls.Control? _document;
        private Border? _bar;
        public event EventHandler? FloatingStateChanged, TopSealChanged;
        public bool Dimmed { get; set; }
        public bool SealsTop { get; set; }
        public (double From, double To)? OpenSpan { get; set; }
        public (double From, double To)? TopSeal => null;

        [Avalonia.Metadata.Content]
        public Avalonia.Controls.Control? Document { get => _document; set { if (_document != null) Children.Remove(_document); _document = value; if (value != null) Children.Add(value); } }
        /// <summary>The row in front of the document. The document stays where it is when the row changes: taking it out and back would rebuild the page view.</summary>
        public Border? Bar
        {
            get => _bar;
            set
            {
                if (ReferenceEquals(_bar, value)) return;
                // A rebuilt row keeps the keyboard on the control that had it, found by its id.
                string? held = _bar is { IsKeyboardFocusWithin: true } && TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Avalonia.Controls.Control at ? Avalonia.Automation.AutomationProperties.GetAutomationId(at) : null;
                if (_bar != null) { (_bar as ToolOptionsBar)?.Retire(); Children.Remove(_bar); }
                _bar = value;
                if (value == null) return;
                SetDock(value, Avalonia.Controls.Dock.Top); Children.Insert(0, value);
                if (!string.IsNullOrEmpty(held)) Dispatcher.UIThread.Post(() => Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(value).OfType<Avalonia.Controls.Control>()
                    .FirstOrDefault(c => Avalonia.Automation.AutomationProperties.GetAutomationId(c) == held)?.Focus(), DispatcherPriority.Input);
            }
        }
    }
}

namespace KillerFamily.Compat
{
    /// <summary>A canvas with WPF's LayoutTransform: it keeps its own size and coordinates and takes the scaled size in its parent.</summary>
    public class Canvas : Avalonia.Controls.Canvas
    {
        public Transform? LayoutTransform
        {
            get => field ?? Transform.Identity;
            set { field = value; RenderTransformOrigin = RelativePoint.TopLeft; RenderTransform = value; InvalidateMeasure(); }
        }
        private double Scale => LayoutTransform is ScaleTransform { ScaleX: > 0 } s ? s.ScaleX : 1;
        protected override Size MeasureCore(Size available) => base.MeasureCore(available / Scale) * Scale;
        protected override void ArrangeCore(Rect final)
        {
            double scale = Scale;
            if (scale == 1) { base.ArrangeCore(final); return; }
            base.ArrangeCore(new Rect(final.Size / scale));
            Bounds = new Rect(final.Position + (Point)(Bounds.Position * scale), Bounds.Size);
        }
    }
}

namespace KillerFamily.Compat
{
    /// <summary>
    /// A picture drawn at the size its DPI gives it, as WPF does. Avalonia's own Image sizes a bitmap by DPI and then
    /// reads that size as pixels, so a page that is not at 96 DPI is cropped or shrunk.
    /// </summary>
    public class Image : Avalonia.Controls.Control
    {
        public static readonly StyledProperty<IImage?> SourceProperty = Avalonia.Controls.Image.SourceProperty.AddOwner<Image>();
        public static readonly StyledProperty<Stretch> StretchProperty = Avalonia.Controls.Image.StretchProperty.AddOwner<Image>();
        static Image()
        {
            AffectsRender<Image>(SourceProperty, StretchProperty);
            AffectsMeasure<Image>(SourceProperty, StretchProperty);
        }
        public IImage? Source { get => GetValue(SourceProperty); set => SetValue(SourceProperty, value); }
        public Stretch Stretch { get => GetValue(StretchProperty); set => SetValue(StretchProperty, value); }
        protected override Size MeasureOverride(Size available) => Source is { } s ? Stretch.CalculateSize(available, s.Size) : default;
        protected override Size ArrangeOverride(Size final) => Source is { } s ? Stretch.CalculateSize(final, s.Size) : default;
        /// <summary>A window that reads right to left turns its controls around, and never a picture.</summary>
        protected override bool BypassFlowDirectionPolicies => true;
        public sealed override void Render(Avalonia.Media.DrawingContext context)
        {
            if (Source is not { Size: { Width: > 0, Height: > 0 } size } source || Bounds.Width <= 0 || Bounds.Height <= 0) return;
            var drawn = size * Stretch.CalculateScaling(Bounds.Size, size);
            using (context.PushClip(new Rect(Bounds.Size)))
            using (context.PushRenderOptions(new() { BitmapInterpolationMode = Filter(source, drawn) })) context.DrawImage(source, source.PixelArea, new Rect(drawn));
        }
        /// <summary>
        /// Down to half size the plain filter already averages every pixel, and it costs a fraction of the one that builds
        /// smaller copies first. Pages are kept at twice the size they show at, so nearly all of them take it.
        /// </summary>
        private Avalonia.Media.Imaging.BitmapInterpolationMode Filter(IImage source, Size drawn)
        {
            var asked = RenderOptions.GetBitmapInterpolationMode(this);
            if (asked == Avalonia.Media.Imaging.BitmapInterpolationMode.None || TopLevel.GetTopLevel(this) is not { } top) return asked;
            double across = Avalonia.VisualExtensions.TransformToVisual(this, top) is { } m ? Math.Sqrt(m.M11 * m.M11 + m.M12 * m.M12) : 1;
            return drawn.Width * across * top.RenderScaling >= source.PixelArea.Width * 0.49
                ? Avalonia.Media.Imaging.BitmapInterpolationMode.LowQuality : Avalonia.Media.Imaging.BitmapInterpolationMode.MediumQuality;
        }
    }
    public static class PictureArea
    {
        extension(IImage picture)
        {
            /// <summary>The whole picture in the units Avalonia draws from: pixels for a bitmap.</summary>
            internal Rect PixelArea => picture is Avalonia.Media.Imaging.Bitmap b ? new(0, 0, b.PixelSize.Width, b.PixelSize.Height) : new(picture.Size);
        }
    }
}
