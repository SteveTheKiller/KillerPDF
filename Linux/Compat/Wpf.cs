// The members the shared files call that Avalonia spells differently.
using System.Collections;
using System.ComponentModel;
using System.Globalization;
using Avalonia.Collections;
using Avalonia.Data;
using Avalonia.Threading;
using System.Windows;

namespace KillerFamily.Compat;

/// <summary>Stands for an x:Null in a theme file: the theme states "nothing" and no default may replace it.</summary>
public sealed class NullResource;

/// <summary>An event WPF has and this toolkit doesn't. Nothing raises it, so a handler for it hooks to nothing.</summary>
public sealed class NeverRaised;

public static class WpfExtensions
{
    public static void AddHandler(this Interactive element, NeverRaised never, Delegate handler, bool handledToo = false) { }
    extension(Visual element)
    {
        public Visibility Visibility
        {
            get => element.IsVisible ? Visibility.Visible : Visibility.Collapsed;
            set => element.IsVisible = value == Visibility.Visible;
        }
        public double ActualWidth => element.Bounds.Width / element.LayoutScale;
        public double ActualHeight => element.Bounds.Height / element.LayoutScale;
        /// <summary>What an element's LayoutTransform scales it by. WPF gives its size in the space inside that scale.</summary>
        internal double LayoutScale => element switch { Grid g => g.Scale, Border { Child: ScaledBody body } => body.Scale, UserControl { Content: Grid body } => body.Scale, ScaledStack s => s.Scale, _ => 1 };
    }
    extension(DataGridColumn column)
    {
        public Visibility Visibility
        {
            get => column.IsVisible ? Visibility.Visible : Visibility.Collapsed;
            set => column.IsVisible = value == Visibility.Visible;
        }
    }
    extension(DataGrid grid)
    {
        public FontStretch FontStretch => TextElement(grid);
    }
    private static FontStretch TextElement(DataGrid grid) => grid.GetValue(Avalonia.Controls.Documents.TextElement.FontStretchProperty);

    // Avalonia brushes and drawings have no freezing step.
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    public static void Freeze(this AvaloniaObject _) { }
    public static void Freeze(this IBrush _) { }
    public static IBrush CloneCurrentValue(this IBrush brush) => brush;
    public static void Freeze(this IImage _) { }
    public static void Freeze(this Pen _) { }

    extension(Dispatcher dispatcher) { public bool HasShutdownStarted => false; public bool HasShutdownFinished => false; }
    extension(FontFamily family) { public string Source => family.ToString(); }
    extension(LinearGradientBrush brush)
    {
        // RelativePoint carries its own unit, so copying the points copies the mapping.
        public BrushMappingMode MappingMode { get => BrushMappingMode.RelativeToBoundingBox; set { } }
        public int ColorInterpolationMode { get => 0; set { } }
    }
    extension(ImageBrush brush)
    {
        public static AvaloniaProperty ImageSourceProperty => ImageBrush.SourceProperty;
        public BitmapSource? ImageSource { get => brush.Source as BitmapSource; set => brush.Source = value; }
        public BrushMappingMode ViewportUnits { get => BrushMappingMode.Absolute; set { } }
        public Rect Viewport { get => brush.DestinationRect.Rect; set => brush.DestinationRect = new RelativeRect(value, RelativeUnit.Absolute); }
    }
    extension(Avalonia.Application? app)
    {
        public Window? MainWindow
        {
            get => (app?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.MainWindow as Window;
            set { if (app?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop) desktop.MainWindow = value; }
        }
        public object FindResource(object key) => app.TryFindResource(key) ?? throw new KeyNotFoundException(key.ToString());
    }
    public static object? FindName(this Avalonia.Controls.Control scope, string name) => Avalonia.Controls.NameScopeExtensions.Find<object>(scope, name);

    public static object? TryFindResource(this IResourceHost? host, object key) =>
        // WPF falls back to the application's resources even before the element is in a window.
        (host?.TryFindResource(key, out var value) == true || Avalonia.Application.Current is { } app && app != host && app.TryFindResource(key, out value)) && value is not NullResource ? value : null;

    /// <summary>Follows a theme resource until the property is set to something else, as WPF does. An Avalonia binding
    /// would live on under the new value and write over it at the next theme change.</summary>
    public static void SetResourceReference(this Avalonia.Controls.Control control, AvaloniaProperty property, object key) => Follow(control, property, control.GetResourceObservable(key));
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<AvaloniaObject, Dictionary<AvaloniaProperty, Follower>> Following = new();
    internal static void Follow(AvaloniaObject element, AvaloniaProperty property, IObservable<object?> resource)
    {
        var all = Following.GetOrCreateValue(element);
        if (all.Remove(property, out var old)) old.Stop();
        // A resource the markup gave the property ends here too, or it would write its own text back at the next language change.
        else Avalonia.Data.BindingOperations.GetBindingExpressionBase(element, property)?.Dispose();
        var follower = all[property] = new Follower(element, property);
        follower.Link = resource.Subscribe(follower);
    }
    private sealed class Follower(AvaloniaObject element, AvaloniaProperty property) : IObserver<object?>
    {
        private bool _set, _stopped;
        private object? _put;
        private IDisposable? _under;
        internal IDisposable? Link { get; set { field = value; if (_stopped) value?.Dispose(); } }
        internal void Stop() { _stopped = true; Link?.Dispose(); _under?.Dispose(); }
        public void OnCompleted() { }
        public void OnError(Exception error) { }
        public void OnNext(object? value)
        {
            if (_stopped) return;
            // A size or margin goes in underneath what the code sets. The code can set the very number the theme has now,
            // which looks like no change at all, and the next theme would then write over it.
            bool below = property.PropertyType.IsValueType && !property.IsDirect;
            if (!below && _set && !Equals(element.GetValue(property), _put)) { Stop(); return; }
            if (value is NullResource) value = null;
            // A key no theme defines leaves a size or margin at the property's own default, as in WPF, not at the inherited value.
            else if (value == AvaloniaProperty.UnsetValue && property.PropertyType.IsValueType) value = property switch
            {
                StyledProperty<double> p => p.GetDefaultValue(element),
                StyledProperty<Thickness> p => p.GetDefaultValue(element),
                StyledProperty<CornerRadius> p => p.GetDefaultValue(element),
                _ => null,
            };
            if (value == null ? property.PropertyType.IsValueType : !property.PropertyType.IsInstanceOfType(value)) return;
            if (below)
            {
                if (!_set) element.ClearValue(property);
                var last = _under;
                _under = element.SetValue(property, value, Avalonia.Data.BindingPriority.StyleTrigger);
                last?.Dispose();
                _set = true;
                return;
            }
            element.SetValue(property, value);
            (_set, _put) = (true, element.GetValue(property));
        }
    }

    /// <summary>Posted, not InvokeAsync, so a failure surfaces instead of sitting in a task nobody reads. WPF returns the operation; no caller uses it.</summary>
    public static object? BeginInvoke(this Dispatcher dispatcher, Action action) { dispatcher.Post(action); return null; }
    public static object? BeginInvoke(this Dispatcher dispatcher, Action action, Avalonia.Threading.DispatcherPriority priority) { dispatcher.Post(action, priority); return null; }
    public static DispatcherOperation BeginInvoke(this Dispatcher dispatcher, Avalonia.Threading.DispatcherPriority priority, Action action) => dispatcher.InvokeAsync(action, priority);

    // WPF draws with a pop for every push; Avalonia hands back the state to dispose.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Avalonia.Media.DrawingContext, Stack<Avalonia.Media.DrawingContext.PushedState>> Pushed = new();
    public static void PushClip(this Avalonia.Media.DrawingContext dc, Geometry clip) => Pushed.GetOrCreateValue(dc).Push(dc.PushGeometryClip(clip));
    public static void Pop(this Avalonia.Media.DrawingContext dc) => Pushed.GetOrCreateValue(dc).Pop().Dispose();
}

public class UserControl : Avalonia.Controls.UserControl
{
    public static readonly AvaloniaProperty VisibilityProperty = IsVisibleProperty, ToolTipProperty = Avalonia.Controls.ToolTip.TipProperty;
    protected EventHook<ContextMenuEventArgs> ContextMenuOpening { get => ((Avalonia.Controls.Control)this).ContextMenuOpening; set { } }
    protected static readonly MouseRoute MouseLeftButtonDownEvent = new("down", false, true), MouseLeftButtonUpEvent = new("up", false, true);
    // WPF falls back to the application's resources even before the control is in a window.
    protected object? TryFindResource(object key) => WpfExtensions.TryFindResource(this, key) ?? (Avalonia.Application.Current is { } app ? WpfExtensions.TryFindResource(app, key) : null);
    public Transform? LayoutTransform
    {
        get => _scaled?.LayoutTransform;
        set
        {
            // Not Avalonia's LayoutTransformControl: content one pixel too wide makes that one drop the height it was given.
            if (_scaled == null)
            {
                var body = (Avalonia.Controls.Control?)Content;
                Content = null;
                Content = _scaled = new Grid();
                if (body != null) _scaled.Children.Add(body);
            }
            _scaled.LayoutTransform = value;
        }
    }
    private Grid? _scaled;
    protected double ActualWidth => Bounds.Width;
    protected double ActualHeight => Bounds.Height;
    protected object FindResource(object key) => TryFindResource(key) ?? throw new KeyNotFoundException(key.ToString());
    protected static readonly MouseRoute PreviewMouseDownEvent = new("down", true);
    protected EventHook<MouseButtonEventArgs> PreviewMouseLeftButtonDown { get => ((Avalonia.Controls.Control)this).PreviewMouseLeftButtonDown; set { } }
    // Nothing raises these: the toolkit's own gesture calls what they are hooked to (Platform/PdfViewer.Pinch.cs).
    protected static readonly NeverRaised ManipulationStartingEvent = new(), ManipulationDeltaEvent = ManipulationStartingEvent, ManipulationCompletedEvent = ManipulationStartingEvent;
    /// <summary>WPF tells a control when its monitor's scaling changes.</summary>
    protected virtual void OnDpiChanged(DpiScale before, DpiScale after) { }
    private double _scaling = 1;
    private void Scaled(object? sender, EventArgs e)
    {
        if (sender is not TopLevel top || top.RenderScaling == _scaling) return;
        var before = new DpiScale(_scaling);
        OnDpiChanged(before, new DpiScale(_scaling = top.RenderScaling));
    }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (TopLevel.GetTopLevel(this) is { } top) { _scaling = top.RenderScaling; top.ScalingChanged += Scaled; }
    }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is { } top) top.ScalingChanged -= Scaled;
        base.OnDetachedFromVisualTree(e);
    }
}

/// <summary>A text box that starts with empty text, as WPF's does, not null.</summary>
public class TextBox : Avalonia.Controls.TextBox
{
    // The field's own border shows the focus. Null would bring back the toolkit's outline.
    private static readonly Avalonia.Controls.Templates.FuncTemplate<Avalonia.Controls.Control> NoAdorner = new(() => new Border { IsVisible = false });
    static TextBox() => TextProperty.OverrideDefaultValue<TextBox>("");
    /// <summary>Never null, as in WPF. The toolkit's own is null once something sets it so.</summary>
    public new string Text { get => base.Text ?? ""; set => base.Text = value; }
    protected override Type StyleKeyOverride => typeof(Avalonia.Controls.TextBox);
    public TextBox() { FocusAdorner = NoAdorner; VerticalScrollBarVisibility = ScrollBarVisibility.Hidden; ScrollViewer.SetHorizontalScrollBarVisibility(this, ScrollBarVisibility.Hidden); }
    public int SelectionLength => Math.Abs(SelectionEnd - base.SelectionStart);
    public new int SelectionStart { get => Math.Min(base.SelectionStart, SelectionEnd); set => base.SelectionStart = value; }
    public static readonly AttachedProperty<double> SelectionOpacityProperty = Wpf.SelectionOpacityProperty;
    public double SelectionOpacity { get => Wpf.GetSelectionOpacity(this); set => Wpf.SetSelectionOpacity(this, value); }
    public static readonly StyledProperty<IBrush?> SelectionTextBrushProperty = SelectionForegroundBrushProperty;
    public IBrush? SelectionTextBrush { get => SelectionForegroundBrush; set => SelectionForegroundBrush = value; }
    /// <summary>Kept, not drawn: Avalonia's text box has no underline or strike of its own.</summary>
    public static readonly StyledProperty<TextDecorationCollection?> TextDecorationsProperty = AvaloniaProperty.Register<TextBox, TextDecorationCollection?>(nameof(TextDecorations));
    public TextDecorationCollection? TextDecorations { get => GetValue(TextDecorationsProperty); set => SetValue(TextDecorationsProperty, value); }
    public event EventHandler<RoutedEventArgs>? SelectionChanged;
    /// <summary>Raised as the text is set, as in WPF. The toolkit's own comes a turn later, when a "this is my own change" flag is already down.</summary>
    public new event EventHandler<TextChangedEventArgs>? TextChanged;
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == SelectionStartProperty || e.Property == SelectionEndProperty) SelectionChanged?.Invoke(this, new());
        else if (e.Property == TextProperty) TextChanged?.Invoke(this, new(TextChangedEvent, this));
    }
    private Avalonia.Controls.Presenters.TextPresenter? _presenter;
    protected override void OnApplyTemplate(Avalonia.Controls.Primitives.TemplateAppliedEventArgs e) { base.OnApplyTemplate(e); _presenter = e.NameScope.Find<Avalonia.Controls.Presenters.TextPresenter>("PART_TextPresenter"); }
    /// <summary>The caret's place beside a character, in the box's own coordinates.</summary>
    public Rect GetRectFromCharacterIndex(int index, bool trailing = false)
    {
        if (_presenter == null) return Rect.Empty;
        var at = _presenter.TextLayout.HitTestTextPosition(trailing ? index + 1 : index);
        return new Rect(_presenter.TranslatePoint(at.Position, this), new Size(0, at.Height));
    }
    public void Select(int start, int length) { CaretIndex = start + length; base.SelectionStart = start; SelectionEnd = start + length; }
    public ScrollBarVisibility VerticalScrollBarVisibility { get => ScrollViewer.GetVerticalScrollBarVisibility(this); set => ScrollViewer.SetVerticalScrollBarVisibility(this, value); }
    public ScrollBarVisibility HorizontalScrollBarVisibility { get => ScrollViewer.GetHorizontalScrollBarVisibility(this); set => ScrollViewer.SetHorizontalScrollBarVisibility(this, value); }
}

public interface IValueConverter : Avalonia.Data.Converters.IValueConverter
{
    new object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture);
    new object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture);
    object? Avalonia.Data.Converters.IValueConverter.Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Convert(value, targetType, parameter, culture);
    object? Avalonia.Data.Converters.IValueConverter.ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => ConvertBack(value, targetType, parameter, culture);
}
public interface IMultiValueConverter : Avalonia.Data.Converters.IMultiValueConverter
{
    object Convert(object[] values, Type targetType, object parameter, CultureInfo culture);
    object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture);
    object? Avalonia.Data.Converters.IMultiValueConverter.Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) => Convert(values.ToArray()!, targetType, parameter!, culture);
}
public static class BindingOperations
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<AvaloniaObject, AvaloniaProperty> Bound = new();
    public static bool IsDataBound(AvaloniaObject target, AvaloniaProperty property) => Bound.TryGetValue(target, out var bound) && bound == property;
    public static void SetBinding(AvaloniaObject target, AvaloniaProperty property, Binding binding)
    {
        if (binding.RelativeSource is { AncestorType: { } kind, AncestorLevel: var level }) { Inside((Avalonia.Controls.Control)target, property, binding.Path, kind, level); return; }
        if (binding is { Path: "ActualWidth" or "ActualHeight", Source: Visual sized, Converter: null })   // a drawn size is no property of its own here
        {
            Watch(sized, Visual.BoundsProperty, () => target.SetValue(property, binding.Path == "ActualWidth" ? sized.Bounds.Width : sized.Bounds.Height));
            return;
        }
        var (from, source) = Source(target, binding);
        Watch(from, source, () =>
        {
            object? value = from.GetValue(source);
            if (binding.Converter != null) value = binding.Converter.Convert(value!, property.PropertyType, binding.ConverterParameter!, CultureInfo.CurrentCulture);
            if (value != null || !property.PropertyType.IsValueType) target.SetValue(property, value);   // nothing yet: WPF keeps the default
        });
        Bound.AddOrUpdate(target, property);
    }
    /// <summary>Follows a property of the control this one sits in, for as long as it sits there.</summary>
    private static void Inside(Avalonia.Controls.Control target, AvaloniaProperty property, string path, Type kind, int level)
    {
        IDisposable? held = null;
        void Follow()
        {
            held?.Dispose(); held = null;
            if (Avalonia.VisualTree.VisualExtensions.GetVisualAncestors(target).Where(kind.IsInstanceOfType).Skip(level - 1).FirstOrDefault() is { } from)
                held = target.Bind(property, from.GetObservable(AvaloniaPropertyRegistry.Instance.FindRegistered(from, path)!));
        }
        target.AttachedToVisualTree += (_, _) => Follow();
        target.DetachedFromVisualTree += (_, _) => { held?.Dispose(); held = null; };
        Follow();
    }
    /// <summary>Follows a property of a plain object for as long as the element is on screen.</summary>
    public static void SetBinding(this Avalonia.Controls.Control target, AvaloniaProperty property, INotifyPropertyChanged item, Func<object?> value)
    {
        PropertyChangedEventHandler changed = (_, _) => target.SetValue(property, value());
        target.AttachedToVisualTree += (_, _) => { item.PropertyChanged -= changed; item.PropertyChanged += changed; changed(null, null!); };
        target.DetachedFromVisualTree += (_, _) => item.PropertyChanged -= changed;
    }
    public static void SetBinding(AvaloniaObject target, AvaloniaProperty property, System.Windows.Data.MultiBinding binding)
    {
        var sources = binding.Bindings.Select(b => Source(target, b)).ToArray();
        void Set() => target.SetValue(property, binding.Converter!.Convert(sources.Select(s => s.From.GetValue(s.Property)).ToArray()!, property.PropertyType, null!, CultureInfo.CurrentCulture));
        foreach (var (from, source) in sources) from.PropertyChanged += (_, e) => { if (e.Property == source) Set(); };
        Set();
        Bound.AddOrUpdate(target, property);
    }
    private static void Watch(AvaloniaObject from, AvaloniaProperty source, Action set) { from.PropertyChanged += (_, e) => { if (e.Property == source) set(); }; set(); }
    private static (AvaloniaObject From, AvaloniaProperty Property) Source(AvaloniaObject target, Binding binding)
    {
        var from = binding.Source as AvaloniaObject ?? target;
        return (from, AvaloniaPropertyRegistry.Instance.FindRegistered(from, binding.Path) ?? throw new ArgumentException(binding.Path));
    }
}

/// <summary>WPF builds a drawn shape from its fill, its line and its outline in one call.</summary>
public sealed class GeometryDrawing(IBrush? fill, Pen? line, Geometry? outline)
{
    public GeometryDrawing() : this(null, null, null) { }
    public IBrush? Brush { get => _drawing.Brush; set => _drawing.Brush = value; }
    public Geometry? Geometry { get => _drawing.Geometry; set => _drawing.Geometry = value; }
    public static implicit operator Drawing(GeometryDrawing d) => d._drawing;
    private readonly Avalonia.Media.GeometryDrawing _drawing = new() { Brush = fill, Pen = (Avalonia.Media.Pen?)line, Geometry = outline };
}
public static class ColorConverter { public static object ConvertFromString(string text) => Color.Parse(text); }

// ---- Collection views: one shared view per collection, as WPF's default view is ----
public sealed class ListCollectionView(IEnumerable source) : IEnumerable
{
    internal DataGridCollectionView View { get; } = new(source);
    public Func<object, bool>? Filter { get => View.Filter; set => View.Filter = value; }
    public void Refresh() => View.Refresh();
    public IEnumerator GetEnumerator() => ((IEnumerable)View).GetEnumerator();
    /// <summary>Avalonia's view already places added and replaced rows in sort order.</summary>
    public bool IsLiveSorting { get; set; }
    public List<string> LiveSortingProperties { get; } = [];
    public int Count => View.Count;
    public Sorts SortDescriptions => new(View);
    public sealed class Sorts(DataGridCollectionView view) : IEnumerable<SortDescription>
    {
        public IEnumerator<SortDescription> GetEnumerator() => view.SortDescriptions.Select(s => new SortDescription(s.PropertyPath ?? "", s.Direction)).ToList().GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public void Clear() => view.SortDescriptions.Clear();
        public void Add(SortDescription sort) => view.SortDescriptions.Add(DataGridSortDescription.FromPath(sort.PropertyName, sort.Direction));
    }
}
public static class CollectionViewSource
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, ListCollectionView> Views = new();
    public static ListCollectionView GetDefaultView(System.Collections.IEnumerable source) => Views.GetValue(source, s => new((System.Collections.IEnumerable)s));
}

/// <summary>A grid that shows a collection through its default view, so the filter and sort reach it.</summary>
public class SharedDataGrid : Avalonia.Controls.DataGrid
{
    protected override Type StyleKeyOverride => typeof(Avalonia.Controls.DataGrid);
    // WPF's grid line is inside the row height; Avalonia adds it below.
    public SharedDataGrid()
    {
        Loaded += (_, _) =>
        {
            if (RowHeight == 28 && GridLinesVisibility == DataGridGridLinesVisibility.Horizontal) RowHeight = 27;
            KillerPDF.Services.ThemeManager.ThemeChanged -= FitColumns; KillerPDF.Services.ThemeManager.ThemeChanged += FitColumns;
        };
        Unloaded += (_, _) => KillerPDF.Services.ThemeManager.ThemeChanged -= FitColumns;
    }
    // The header strip runs on over the scroll bar, in the table's own header look.
    protected override void OnApplyTemplate(Avalonia.Controls.Primitives.TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (ColumnHeaderTheme != null && e.NameScope.Find<DataGridColumnHeader>("PART_TopRightCornerHeader") is { } corner) corner.Theme = ColumnHeaderTheme;
    }
    // Made narrower, or given a theme with a wider scroll bar, Avalonia's table can leave its star columns wider than the room and scroll sideways; they are fitted again.
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (e.NewSize.Width < e.PreviousSize.Width) FitColumns();
    }
    private void FitColumns() => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
    {
        foreach (var (column, star) in Columns.Where(c => c.IsVisible && c.Width.IsStar).Select(c => (c, c.Width)).ToList())
        {
            column.Width = new DataGridLength(Math.Max(1, column.MinWidth));
            column.Width = new DataGridLength(star.Value, DataGridLengthUnitType.Star);
        }
    }, DispatcherPriority.Background);
    public new IEnumerable? ItemsSource
    {
        get => base.ItemsSource;
        set
        {
            base.ItemsSource = value == null ? null : (Items = CollectionViewSource.GetDefaultView(value)).View;
            SelectedIndex = -1;   // Avalonia selects the first row by itself
        }
    }
    /// <summary>The rows as shown: filtered and sorted.</summary>
    public ListCollectionView Items { get; private set; } = new(Array.Empty<object>());
    public new object? CurrentItem { get => SelectedItem; set { if (value != null && !SelectedItems.Contains(value)) SelectedItem = value; } }
    public void UnselectAll() { if (SelectionMode == DataGridSelectionMode.Single) SelectedItem = null; else SelectedItems.Clear(); }
    public RowFinder ItemContainerGenerator => new(this);
    public new ContextMenu? ContextMenu { get => (ContextMenu?)base.ContextMenu; set => base.ContextMenu = value; }
}

// ---- Drawing ----
public enum PenLineCap { Flat, Square, Round, Triangle }
public sealed class Pen(IBrush brush, double thickness)
{
    private readonly Avalonia.Media.Pen _pen = new(brush, thickness);
    public static implicit operator Avalonia.Media.Pen?(Pen? pen) => pen?._pen;
    public double MiterLimit { set => _pen.MiterLimit = value; }
    public PenLineJoin LineJoin { set => _pen.LineJoin = value; }
    // Avalonia has one cap for both ends and no triangle; a tapered end draws flat.
    public PenLineCap StartLineCap { set { if (value == PenLineCap.Round) _pen.LineCap = Avalonia.Media.PenLineCap.Round; } }
    public PenLineCap EndLineCap { set { if (value == PenLineCap.Round) _pen.LineCap = Avalonia.Media.PenLineCap.Round; } }
}
public sealed class DrawingContext(Avalonia.Media.DrawingContext dc, bool recording = false) : IDisposable
{
    public void Dispose() => dc.Dispose();
    private readonly Stack<Avalonia.Media.DrawingContext.PushedState> _pushed = [];
    public static implicit operator DrawingContext(Avalonia.Media.DrawingContext dc) => new(dc);
    public void DrawEllipse(IBrush? fill, Pen? pen, Point at, double rx, double ry) => dc.DrawEllipse(fill, (Avalonia.Media.Pen?)pen, at, rx, ry);
    public void DrawGeometry(IBrush? fill, Pen? pen, Geometry geometry) => dc.DrawGeometry(fill, (Avalonia.Media.Pen?)pen, geometry);
    public void DrawLine(Pen? pen, Point a, Point b) { if ((Avalonia.Media.Pen?)pen is { } line) dc.DrawLine(line, a, b); }
    public void DrawRectangle(IBrush? fill, Pen? pen, Rect area) => dc.DrawRectangle(fill, (Avalonia.Media.Pen?)pen, area);
    public void DrawRoundedRectangle(IBrush? fill, Pen? pen, Rect area, double rx, double ry) => dc.DrawRectangle(fill, (Avalonia.Media.Pen?)pen, area, rx, ry);
    internal void DrawRounded(IBrush? fill, Pen? pen, RoundedRect area) => dc.DrawRectangle(fill, (Avalonia.Media.Pen?)pen, area);
    /// <summary>WPF fades everything drawn under this as one picture. Avalonia's PushOpacity fades each stroke on its
    /// own, so overlaps build up; a mask makes it one layer.</summary>
    public void PushOpacity(double opacity) => _pushed.Push(PushLayer(dc, opacity));
    internal static Avalonia.Media.DrawingContext.PushedState PushLayer(Avalonia.Media.DrawingContext dc, double opacity) =>
        dc.PushOpacityMask(new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Avalonia.Media.Colors.Black, opacity), new Rect(-20000, -20000, 60000, 60000));
    public void DrawGlyphRun(IBrush brush, GlyphRun run) => dc.DrawGlyphRun(brush, run.Run);
    public void DrawImage(IImage picture, Rect area)
    {
        // A recorded drawing keeps shapes and text only, so there a picture goes in as the fill of its own area.
        if (recording && (picture is System.Windows.Media.Imaging.BitmapImage file ? (Avalonia.Media.Imaging.Bitmap)file : picture) is Avalonia.Media.IImageBrushSource source)
            dc.DrawRectangle(new Avalonia.Media.ImageBrush(source) { Stretch = Avalonia.Media.Stretch.Fill }, null, area);
        else dc.DrawImage(picture, picture.PixelArea, area);
    }
    public void DrawText(Avalonia.Media.FormattedText text, Point at) => dc.DrawText(text, at);
    public void PushClip(Geometry clip) => _pushed.Push(dc.PushGeometryClip(clip));
    public void PushTransform(Transform transform) => _pushed.Push(dc.PushTransform(transform.Value));
    /// <summary>WPF maps the mask to whatever is drawn under it; Avalonia asks for the area.</summary>
    public void PushOpacityMask(IBrush mask, Rect area) => _pushed.Push(dc.PushOpacityMask(mask, area));
    public void Pop() => _pushed.Pop().Dispose();
}
public class StreamGeometry : Avalonia.Media.StreamGeometry { public new FigureContext Open() => new(base.Open()); }
public sealed class FigureContext(Avalonia.Media.StreamGeometryContext ctx) : IDisposable
{
    private bool _open, _closed;
    public void BeginFigure(Point start, bool isFilled, bool isClosed) { End(); ctx.BeginFigure(start, isFilled); (_open, _closed) = (true, isClosed); }
    public void LineTo(Point to, bool stroked, bool smooth) => ctx.LineTo(to, stroked);
    public void ArcTo(Point to, Size radius, double angle, bool large, SweepDirection sweep, bool stroked, bool smooth) => ctx.ArcTo(to, radius, angle * Math.PI / 180, large, sweep, stroked);
    public void PolyLineTo(IEnumerable<Point> points, bool stroked, bool smooth) { foreach (var point in points) ctx.LineTo(point, stroked); }
    private void End() { if (_open) ctx.EndFigure(_closed); _open = false; }
    public void Dispose() { End(); ctx.Dispose(); }
}

public enum BitmapScalingMode { NearestNeighbor, HighQuality }
public readonly record struct Int32Rect(int X, int Y, int Width, int Height) { public static Int32Rect Empty => default; }
public enum PixelFormats { Bgra32, Pbgra32, Bgr32, Rgb24, Gray8, Other }
public sealed class WriteableBitmap(int width, int height, double dpiX, double dpiY, PixelFormats format)
{
    public WriteableBitmap(int width, int height, double dpiX, double dpiY, PixelFormats format, object? _) : this(width, height, dpiX, dpiY, format) { }
    private Avalonia.Media.Imaging.WriteableBitmap Make(bool solid) => new(new PixelSize(width, height), new Avalonia.Vector(dpiX, dpiY), Avalonia.Platform.PixelFormats.Bgra8888,
        solid ? Avalonia.Platform.AlphaFormat.Opaque : format == PixelFormats.Pbgra32 ? Avalonia.Platform.AlphaFormat.Premul : Avalonia.Platform.AlphaFormat.Unpremul);
    // Made on first use: pixels that fill it and have no see-through part make a solid picture, which draws much faster.
    private Avalonia.Media.Imaging.WriteableBitmap _bitmap { get => field ??= Make(false); set; }
    private bool _made;
    public static implicit operator BitmapSource(WriteableBitmap b) => b._bitmap;
    public void Freeze() { }
    // Drawing straight into the picture's memory, between Lock and Unlock.
    private Avalonia.Platform.ILockedFramebuffer? _locked;
    public void Lock() { _made = true; _locked = _bitmap.Lock(); }
    public void Unlock() { _locked?.Dispose(); _locked = null; }
    public nint BackBuffer => _locked!.Address;
    public int BackBufferStride => _locked!.RowBytes;
    public void AddDirtyRect(Int32Rect _) { }
    public void WritePixels(Int32Rect area, byte[] pixels, int stride, int offset)
    {
        if (!_made && offset == 0 && stride == width * 4 && area == new Int32Rect(0, 0, width, height)) _bitmap = Make(KillerFamily.Compat.Pixels.Solid(pixels.AsSpan(0, stride * height)));
        _made = true;
        using var buffer = _bitmap.Lock();
        for (int y = 0; y < area.Height; y++)
            System.Runtime.InteropServices.Marshal.Copy(pixels, offset + y * stride, buffer.Address + (area.Y + y) * buffer.RowBytes + area.X * 4, area.Width * 4);
    }
}
public abstract record PathSegment { internal abstract void Draw(Avalonia.Media.StreamGeometryContext ctx); }
public sealed record BezierSegment(Point First, Point Second, Point To, bool Stroked) : PathSegment
{ internal override void Draw(Avalonia.Media.StreamGeometryContext ctx) => ctx.CubicBezierTo(First, Second, To, Stroked); }
public sealed record ArcSegment(Point To, Size Radius, double Angle, bool Large, SweepDirection Sweep, bool Stroked) : PathSegment
{ internal override void Draw(Avalonia.Media.StreamGeometryContext ctx) => ctx.ArcTo(To, Radius, Angle * Math.PI / 180, Large, Sweep, Stroked); }
public sealed record LineSegment(Point To, bool Stroked) : PathSegment
{ public Point Point => To; internal override void Draw(Avalonia.Media.StreamGeometryContext ctx) => ctx.LineTo(To, Stroked); }
public sealed record PolyLineSegment(IReadOnlyList<Point> Points, bool Stroked) : PathSegment
{ internal override void Draw(Avalonia.Media.StreamGeometryContext ctx) { foreach (var point in Points) ctx.LineTo(point, Stroked); } }
public sealed class PathFigure
{
    public PathFigure() { }
    public PathFigure(Point start, IEnumerable<PathSegment> segments, bool closed) { StartPoint = start; Segments = [.. segments]; IsClosed = closed; }
    public Point StartPoint { get; set; }
    public bool IsClosed { get; set; }
    public bool IsFilled { get; set; } = true;
    public List<PathSegment> Segments { get; } = [];
}
public sealed class PathGeometry : Avalonia.Media.StreamGeometry
{
    public PathGeometry() { }
    /// <summary>Figures added one at a time; the outline is drawn when the caller freezes it.</summary>
    public List<PathFigure> Figures { get; } = [];
    public Avalonia.Media.FillRule? FillRule { get; set; }
    private bool _drawn;
    /// <summary>Draws the figures once, whichever comes first: freezing, or being asked for an outline.</summary>
    public void Freeze() { if (!_drawn && Figures.Count > 0) Draw(Figures); }
    public Geometry GetWidenedPathGeometry(Pen pen) { var edge = Outlines.Widen(this, (Avalonia.Media.Pen)pen!); edge.Freeze(); return edge; }
    public PathGeometry(IEnumerable<PathFigure> figures) => Draw(figures);
    private void Draw(IEnumerable<PathFigure> figures)
    {
        _drawn = true;
        using var ctx = Open();
        if (FillRule is { } rule) ctx.SetFillRule(rule);
        foreach (var figure in figures)
        {
            ctx.BeginFigure(figure.StartPoint, figure.IsFilled);
            foreach (var segment in figure.Segments) segment.Draw(ctx);
            ctx.EndFigure(figure.IsClosed);
        }
    }
}

public enum MessageBoxButton { OK, OKCancel, YesNo, YesNoCancel }
public enum MessageBoxImage { None, Information, Question, Warning, Error }
public enum MessageBoxResult { None, OK, Cancel, Yes, No }
public static class MessageBox
{
    public static MessageBoxResult Show(string message, string title, MessageBoxButton buttons, MessageBoxImage image) => Show(null, message, title, buttons, image);
    public static MessageBoxResult Show(Window? owner, string message, string title, MessageBoxButton buttons, MessageBoxImage image)
    {
        var result = MessageBoxResult.No;
        var box = new Window { Title = title, SizeToContent = SizeToContent.WidthAndHeight, CanResize = false };
        Button Choice(string text, MessageBoxResult value) { var b = new Button { Content = text, MinWidth = 75 }; b.Click += (_, _) => { result = value; box.Close(); }; return b; }
        box.Content = new StackPanel { Margin = new Thickness(8), Spacing = 8, Children = { new TextBlock { Text = message, MaxWidth = 420, TextWrapping = TextWrapping.Wrap },
            new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 4, Children = { Choice(buttons == MessageBoxButton.OK ? "OK" : "Yes", MessageBoxResult.Yes), new Border { IsVisible = buttons == MessageBoxButton.YesNo, Child = Choice("No", MessageBoxResult.No) } } } } };
        var frame = new DispatcherFrame();
        box.Closed += (_, _) => frame.Continue = false;
        if (owner != null) _ = box.ShowDialog(owner); else box.Show();
        Dispatcher.UIThread.PushFrame(frame);
        return result;
    }
}
