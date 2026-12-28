// The members the shared files call that Avalonia spells differently.
using System.Collections;
using System.ComponentModel;
using System.Globalization;
using Avalonia.Collections;
using Avalonia.Data;
using Avalonia.Threading;
using Avalonia.VisualTree;
using System.Windows;

namespace KillerFamily.Compat;

/// <summary>Stands for an x:Null in a theme file: the theme states "nothing" and no default may replace it.</summary>
public sealed class NullResource;

public static class WpfExtensions
{
    extension(Visual element)
    {
        public Visibility Visibility
        {
            get => element.IsVisible ? Visibility.Visible : Visibility.Collapsed;
            set => element.IsVisible = value == Visibility.Visible;
        }
        public double ActualWidth => element.Bounds.Width / (element is Grid g ? g.Scale : 1);
        public double ActualHeight => element.Bounds.Height / (element is Grid g ? g.Scale : 1);
    }
#if !NO_TABLES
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
#endif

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
    // Nullable, because Application.Current is null until the app exists.
    extension(Avalonia.Application? app)
    {
        public Window? MainWindow => (app?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.MainWindow as Window;
        public object FindResource(object key) => app.TryFindResource(key) ?? throw new KeyNotFoundException(key.ToString());
    }
    public static object? FindName(this Avalonia.Controls.Control scope, string name) =>
        Registered.TryGetValue(scope, out var own) && own.TryGetValue(name, out var found) ? found : Avalonia.Controls.NameScopeExtensions.Find<object>(scope, name);

    // Avalonia closes a window's name scope once its XAML has loaded, so a name given later in code
    // is kept here, beside the element it was registered on, and FindName looks here first.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Avalonia.Controls.Control, Dictionary<string, object>> Registered = new();
    public static void RegisterName(this Avalonia.Controls.Control scope, string name, object element) => Registered.GetOrCreateValue(scope)[name] = element;
    public static void UnregisterName(this Avalonia.Controls.Control scope, string name) { if (Registered.TryGetValue(scope, out var own)) own.Remove(name); }

    public static object? TryFindResource(this IResourceHost? host, object key) =>
        // WPF falls back to the application's resources even before the element is in a window.
        (host?.TryFindResource(key, out var value) == true ||Avalonia.Application.Current is { } app && app != host && app.TryFindResource(key, out value)) && value is not NullResource ? value : null;
    /// <summary>WPF's FindResource on any element. Avalonia's own returns UnsetValue for an element not yet in a window;
    /// this one is the closer match for a StyledElement, so the shared files get the application's value as in WPF.</summary>
    public static object FindResource(this StyledElement element, object key) => TryFindResource(element, key) ?? throw new KeyNotFoundException(key.ToString());

    /// <summary>Follows a theme resource until the property is set to something else, as WPF does. An Avalonia binding
    /// would live on under the new value and write over it at the next theme change.</summary>
    public static void SetResourceReference(this Avalonia.Controls.Control control, AvaloniaProperty property, object key) => Follow(control, property, control.GetResourceObservable(key));
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<AvaloniaObject, Dictionary<AvaloniaProperty, Follower>> Following = new();
    internal static void Follow(AvaloniaObject element, AvaloniaProperty property, IObservable<object?> resource)
    {
        var all = Following.GetOrCreateValue(element);
        all.Remove(property, out var old);
        var follower = all[property] = new Follower(element, property);
        follower.Link = resource.Subscribe(follower);
        // Only now, so that asking for the same resource again changes nothing, as in WPF. The other way round the
        // property drops to its default in between, and code that asks on every layout pass never lets the layout end.
        old?.Stop();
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
            // The theme has WPF's three states where Avalonia shows or hides.
            if (value is Visibility shown && property == Visual.IsVisibleProperty) value = shown == Visibility.Visible;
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

    extension(Dispatcher)
    {
        /// <summary>WPF's dispatcher for the calling thread. Avalonia has one UI dispatcher, and the shared files only ask from the UI thread.</summary>
        public static Dispatcher CurrentDispatcher => Dispatcher.UIThread;
    }

    public static void BeginInvoke(this Dispatcher dispatcher, Action action) => dispatcher.Post(action);
    public static void BeginInvoke(this Dispatcher dispatcher, Action action, DispatcherPriority priority) => dispatcher.Post(action, priority);
    public static DispatcherOperation BeginInvoke(this Dispatcher dispatcher, DispatcherPriority priority, Action action) => dispatcher.InvokeAsync(action, priority);

    // WPF draws with a pop for every push; Avalonia hands back the state to dispose.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Avalonia.Media.DrawingContext, Stack<Avalonia.Media.DrawingContext.PushedState>> Pushed = new();
    public static void PushClip(this Avalonia.Media.DrawingContext dc, Geometry clip) => Pushed.GetOrCreateValue(dc).Push(dc.PushGeometryClip(clip));
    public static void Pop(this Avalonia.Media.DrawingContext dc) => Pushed.GetOrCreateValue(dc).Pop().Dispose();
}

public class UserControl : Avalonia.Controls.UserControl
{
    public static readonly AvaloniaProperty VisibilityProperty = IsVisibleProperty, ToolTipProperty = Avalonia.Controls.ToolTip.TipProperty;
    protected void SetResourceReference(AvaloniaProperty property, object key) => WpfExtensions.SetResourceReference(this, property, key);
    public EventHook<System.Windows.Input.MouseWheelEventArgs> PreviewMouseWheel { get => ((Avalonia.Controls.Control)this).PreviewMouseWheel; set { } }
    protected EventHook<ContextMenuEventArgs> ContextMenuOpening { get => ((Avalonia.Controls.Control)this).ContextMenuOpening; set { } }
    protected static readonly MouseRoute MouseLeftButtonDownEvent = new("down", false, true), MouseLeftButtonUpEvent = new("up", false, true), PreviewMouseRightButtonUpEvent = new("up", true, RightOnly: true);
    public double ActualWidth => Bounds.Width;
    public double ActualHeight => Bounds.Height;
    // WPF falls back to the application's resources even before the control is in a window.
    protected object? TryFindResource(object key) => WpfExtensions.TryFindResource(this, key) ?? (Avalonia.Application.Current is { } app ? WpfExtensions.TryFindResource(app, key) : null);
    public object FindResource(object key) => TryFindResource(key) ?? throw new KeyNotFoundException(key.ToString());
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
}

/// <summary>A text box that starts with empty text, as WPF's does, not null.</summary>
public class TextBox : Avalonia.Controls.TextBox
{
    // The field's own border shows the focus. Null would bring back the toolkit's outline.
    private static readonly Avalonia.Controls.Templates.FuncTemplate<Avalonia.Controls.Control> NoAdorner = new(() => new Border { IsVisible = false });
    static TextBox() => TextProperty.OverrideDefaultValue<TextBox>("");
    protected override Type StyleKeyOverride => typeof(Avalonia.Controls.TextBox);
    public TextBox() { FocusAdorner = NoAdorner; VerticalScrollBarVisibility = ScrollBarVisibility.Hidden; ScrollViewer.SetHorizontalScrollBarVisibility(this, ScrollBarVisibility.Hidden); }
    /// <summary>Raised before the setter returns, as WPF's is. Avalonia's own comes a moment later, after a caller that
    /// set the text under a "loading" flag, or with the handler taken off, has finished. For a key or typed text it
    /// comes at the end of that input, when the caret is in its new place.</summary>
    public new event EventHandler<TextChangedEventArgs>? TextChanged;
    private int _inputs;
    private bool _changed;
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != TextProperty) return;
        if (_inputs > 0) _changed = true;
        else TextChanged?.Invoke(this, new TextChangedEventArgs(TextChangedEvent));
    }
    protected override void OnTextInput(TextInputEventArgs e) => Input(() => base.OnTextInput(e));
    protected override void OnKeyDown(Avalonia.Input.KeyEventArgs e) => Input(() => base.OnKeyDown(e));
    private void Input(Action handle)
    {
        _inputs++;
        try { handle(); }
        finally
        {
            if (--_inputs == 0 && _changed)
            {
                _changed = false;
                TextChanged?.Invoke(this, new TextChangedEventArgs(TextChangedEvent));
            }
        }
    }
    public void Select(int start, int length) { CaretIndex = start + length; SelectionStart = start; SelectionEnd = start + length; }
    /// <summary>How many characters are selected, whichever way the selection was dragged.</summary>
    public int SelectionLength { get => Math.Abs(SelectionEnd - SelectionStart); set => Select(Math.Min(SelectionStart, SelectionEnd), value); }
    public ScrollBarVisibility VerticalScrollBarVisibility { get => ScrollViewer.GetVerticalScrollBarVisibility(this); set => ScrollViewer.SetVerticalScrollBarVisibility(this, value); }
}

/// <summary>WPF's password field: a text box that shows dots and gives its text as Password.</summary>
public class PasswordBox : TextBox
{
    // Its own theme, not the text box's.
    protected override Type StyleKeyOverride => typeof(PasswordBox);
    // No input method, as in WPF: one for Chinese would show the password's letters in its list of characters.
    public PasswordBox() { PasswordChar = '●'; Avalonia.Input.InputMethod.SetIsInputMethodEnabled(this, false); TextChanged += (_, _) => PasswordChanged?.Invoke(this, new RoutedEventArgs()); }
    public string Password { get => Text ?? ""; set => Text = value; }
    public event RoutedEventHandler? PasswordChanged;
}

public interface IValueConverter : Avalonia.Data.Converters.IValueConverter
{
    new object? Convert(object value, Type targetType, object parameter, CultureInfo culture);
    new object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture);
    object? Avalonia.Data.Converters.IValueConverter.Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Convert(value!, targetType, parameter!, culture);
    object? Avalonia.Data.Converters.IValueConverter.ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => ConvertBack(value!, targetType, parameter!, culture);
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
        var values = Values(target, property, binding);
        if (binding.Converter is { } converter)
        {
            // One way through the converter, which gets the target's type and the parameter as WPF gives them.
            target.Bind(property, new Converted(values,
                value => converter.Convert(value!, property.PropertyType, binding.ConverterParameter!, CultureInfo.CurrentCulture)));
        }
        else
        {
            target.Bind(property, values);
            if (binding.Mode == BindingMode.TwoWay && Source(target, binding) is AvaloniaObject source && Read(source, binding.Path, property) is { } from)
                target.PropertyChanged += (_, e) => { if (e.Property == property) source.SetCurrentValue(from, As(from.PropertyType, e.NewValue)); };
        }
        Bound.AddOrUpdate(target, property);
    }
    /// <summary>A number in the source's own type, as WPF turns a slider's double into an int. Avalonia refuses the double.</summary>
    private static object? As(Type type, object? value) =>
        type.IsPrimitive && value is IConvertible number && value.GetType() != type ? number.ToType(type, CultureInfo.InvariantCulture) : value;
    public static void SetBinding(AvaloniaObject target, AvaloniaProperty property, System.Windows.Data.MultiBinding binding)
    {
        target.Bind(property, new Joined([.. binding.Bindings.Select(one => Values(target, property, one))],
            values => binding.Converter!.Convert(values!, property.PropertyType, binding.ConverterParameter!, CultureInfo.CurrentCulture)));
        Bound.AddOrUpdate(target, property);
    }

    private static object? Source(AvaloniaObject target, Binding binding) => binding.RelativeSource != null ? target : binding.Source;
    /// <summary>The property a path names. One Avalonia has under another name reads the property it is bound to.</summary>
    private static AvaloniaProperty Read(AvaloniaObject source, PropertyPath path, AvaloniaProperty bound) =>
        path.Property ?? AvaloniaPropertyRegistry.Instance.FindRegistered(source, path.Path) ?? bound;
    private static IObservable<object?> Values(AvaloniaObject target, AvaloniaProperty property, Binding binding)
    {
        if (binding.RelativeSource is { Mode: System.Windows.Data.RelativeSourceMode.FindAncestor } above) return new FromAbove((Visual)target, above, source => Of(source));
        return Source(target, binding) is AvaloniaObject source ? Of(source) : new FromModel(binding.Source!, binding.Path.Path);

        IObservable<object?> Of(AvaloniaObject source)
        {
            if (binding.Path.Path is not ("ActualWidth" or "ActualHeight")) return source.GetObservable(Read(source, binding.Path, property));
            bool width = binding.Path.Path == "ActualWidth";   // here a part of Bounds, not a property of its own
            return source.GetObservable(Visual.BoundsProperty, at => (object?)(width ? at.Width : at.Height));
        }
    }

    private sealed class Ending(Action end) : IDisposable { public void Dispose() => end(); }
    private sealed class Taking(Action<object?> take) : IObserver<object?>
    {
        public void OnNext(object? value) => take(value);
        public void OnError(Exception error) { }
        public void OnCompleted() { }
    }

    /// <summary>Follows an element above the target, which is only there while the target is in a window.</summary>
    private sealed class FromAbove(Visual target, System.Windows.Data.RelativeSource above, Func<AvaloniaObject, IObservable<object?>> of) : IObservable<object?>
    {
        public IDisposable Subscribe(IObserver<object?> observer)
        {
            IDisposable? link = null;
            void Attach()
            {
                link?.Dispose();
                link = target.GetVisualAncestors().Where(one => above.AncestorType!.IsInstanceOfType(one)).ElementAtOrDefault(above.AncestorLevel - 1) is { } source
                    ? of(source).Subscribe(new Taking(observer.OnNext)) : null;
            }
            void Attached(object? sender, VisualTreeAttachmentEventArgs e) => Attach();
            void Detached(object? sender, VisualTreeAttachmentEventArgs e) { link?.Dispose(); link = null; }
            target.AttachedToVisualTree += Attached;
            target.DetachedFromVisualTree += Detached;
            Attach();
            return new Ending(() => { target.AttachedToVisualTree -= Attached; target.DetachedFromVisualTree -= Detached; link?.Dispose(); });
        }
    }

    // How to read a plain object's property. A native build cannot look one up by its name.
    private static readonly Dictionary<(Type Model, string Property), Func<object, object?>> Readers = new()
    {
        [(typeof(KillerFamily.Layout.ShortcutHints), nameof(KillerFamily.Layout.ShortcutHints.MenuVisibility))] = hints => ((KillerFamily.Layout.ShortcutHints)hints).MenuVisibility,
    };
    /// <summary>Lets code bind to a property of an app's own plain object. The app says how to read it, once, at its start.</summary>
    public static void Reads<TModel>(string property, Func<TModel, object?> read) where TModel : class => Readers[(typeof(TModel), property)] = model => read((TModel)model);

    /// <summary>Follows a property of a plain object that tells of its changes.</summary>
    private sealed class FromModel(object source, string path) : IObservable<object?>
    {
        private readonly Func<object, object?> _read = Readers.TryGetValue((source.GetType(), path), out var read) ? read
            : throw new InvalidOperationException($"The app does not say how to read {source.GetType().Name}.{path}. Add BindingOperations.Reads<{source.GetType().Name}> to its start.");
        private object? Now() => _read(source);
        public IDisposable Subscribe(IObserver<object?> observer)
        {
            void Changed(object? sender, PropertyChangedEventArgs e) { if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == path) observer.OnNext(Now()); }
            var tells = source as INotifyPropertyChanged;
            if (tells != null) tells.PropertyChanged += Changed;
            observer.OnNext(Now());
            return new Ending(() => { if (tells != null) tells.PropertyChanged -= Changed; });
        }
    }

    /// <summary>The newest value of each, joined again whenever one changes.</summary>
    private sealed class Joined(IObservable<object?>[] parts, Func<object?[], object?> join) : IObservable<object?>
    {
        public IDisposable Subscribe(IObserver<object?> observer)
        {
            var values = new object?[parts.Length];
            Array.Fill(values, AvaloniaProperty.UnsetValue);
            bool ready = false;
            var links = new IDisposable[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                int at = i;
                links[i] = parts[i].Subscribe(new Taking(value => { values[at] = value; if (ready) observer.OnNext(join([.. values])); }));
            }
            ready = true;
            observer.OnNext(join([.. values]));
            return new Ending(() => { foreach (var link in links) link.Dispose(); });
        }
    }

    private sealed class Converted(IObservable<object?> inner, Func<object?, object?> map) : IObservable<object?>
    {
        public IDisposable Subscribe(IObserver<object?> observer) => inner.Subscribe(new Relay(observer, map));
        private sealed class Relay(IObserver<object?> outer, Func<object?, object?> map) : IObserver<object?>
        {
            public void OnNext(object? value) => outer.OnNext(map(value));
            public void OnError(Exception error) => outer.OnError(error);
            public void OnCompleted() => outer.OnCompleted();
        }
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

/// <summary>WPF's BooleanToVisibilityConverter. A translated Visibility binding lands on IsVisible, which takes the bool as it is.</summary>
public sealed class BooleanToVisibilityConverter : Avalonia.Data.Converters.IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool shown = value is true;
        return targetType == typeof(Visibility) ? (shown ? Visibility.Visible : Visibility.Collapsed) : shown;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true || value is Visibility.Visible;
}

#if !NO_TABLES   // an app without tables defines this and leaves out Avalonia.Controls.DataGrid
// ---- Collection views: one shared view per collection, as WPF's default view is ----
public sealed class ListCollectionView(IEnumerable source) : IEnumerable, System.Collections.Specialized.INotifyCollectionChanged
{
    internal DataGridCollectionView View { get; } = new(source);
    public event System.Collections.Specialized.NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add => ((System.Collections.Specialized.INotifyCollectionChanged)View).CollectionChanged += value;
        remove => ((System.Collections.Specialized.INotifyCollectionChanged)View).CollectionChanged -= value;
    }
    public Func<object, bool>? Filter { get => View.Filter; set => View.Filter = value; }
    public void Refresh() => View.Refresh();
    public IEnumerator GetEnumerator() => ((IEnumerable)View).GetEnumerator();
    /// <summary>Avalonia's view already places added and replaced rows in sort order.</summary>
    public bool IsLiveSorting { get; set; }
    public List<string> LiveSortingProperties { get; } = [];
    public int Count => View.Count;
    public Sorts SortDescriptions => new(View);
    public IDisposable DeferRefresh() => View.DeferRefresh();
    public System.Globalization.CultureInfo Culture { get => View.Culture; set => View.Culture = value; }
    /// <summary>One comparer for the whole row, as WPF's CustomSort; setting it replaces the sort descriptions.</summary>
    public IComparer? CustomSort
    {
        get => _customSort;
        set
        {
            _customSort = value;
            View.SortDescriptions.Clear();
            if (value != null) View.SortDescriptions.Add(DataGridSortDescription.FromComparer(Comparer<object>.Create(value.Compare)));
        }
    }
    private IComparer? _customSort;
    public Groups GroupDescriptions => new(View);
    public sealed class Groups(DataGridCollectionView view)
    {
        public void Clear() => view.GroupDescriptions.Clear();
        public void Add(PropertyGroupDescription group) => view.GroupDescriptions.Add(new DataGridPathGroupDescription(group.PropertyName));
    }
    public sealed class Sorts(DataGridCollectionView view) : IEnumerable<SortDescription>
    {
        public IEnumerator<SortDescription> GetEnumerator() => view.SortDescriptions.Select(s => new SortDescription(s.PropertyPath ?? "", s.Direction)).ToList().GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public void Clear() => view.SortDescriptions.Clear();
        public void Add(SortDescription sort) => view.SortDescriptions.Add(DataGridSortDescription.FromPath(sort.PropertyName, sort.Direction));
    }
}
/// <summary>Groups rows by the value of one property.</summary>
public sealed class PropertyGroupDescription(string propertyName) { public string PropertyName { get; } = propertyName; }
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
    // The header strip runs on over the scroll bar, in the table's own header look. It shares the bar's column, so it takes no room
    // for a title it doesn't have: that made the column wider than the bar, which then stood off the table's edge.
    protected override void OnApplyTemplate(Avalonia.Controls.Primitives.TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (ColumnHeaderTheme == null || e.NameScope.Find<DataGridColumnHeader>("PART_TopRightCornerHeader") is not { } corner) return;
        corner.Theme = ColumnHeaderTheme;
        corner.Padding = default;
        corner.MinWidth = 0;
    }
    /// <summary>How far so many notches of the wheel move a table of this height. WheelNotch.Register sets it; an app that doesn't
    /// call that keeps Avalonia's 50 pixels a notch.</summary>
    internal static Func<double, double, double>? WheelStep { get; set; }
    // The table moves by 50 times what the event says, so it's handed the family's step in those terms and still does the rest itself.
    protected override void OnPointerWheelChanged(Avalonia.Input.PointerWheelEventArgs e)
    {
        double notches = e.Delta.Y;
        if (WheelStep == null || notches == 0 || notches != Math.Round(notches) || (e.KeyModifiers & (Avalonia.Input.KeyModifiers.Control | Avalonia.Input.KeyModifiers.Shift | Avalonia.Input.KeyModifiers.Alt)) != 0)
        {
            base.OnPointerWheelChanged(e);
            return;
        }
        var longer = new Avalonia.Input.PointerWheelEventArgs(e.Source!, e.Pointer, this, e.GetPosition(this), e.Timestamp, e.Properties, e.KeyModifiers,
            new Vector(e.Delta.X, WheelStep(notches, Bounds.Height) / 50)) { RoutedEvent = e.RoutedEvent, Handled = e.Handled };
        base.OnPointerWheelChanged(longer);
        e.Handled = longer.Handled;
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
#endif

// ---- Drawing ----
public enum PenLineCap { Flat, Square, Round, Triangle }
public sealed class Pen(IBrush brush, double thickness)
{
    private readonly Avalonia.Media.Pen _pen = new(brush, thickness);
    public static implicit operator Avalonia.Media.Pen?(Pen? pen) => pen?._pen;
    internal Avalonia.Media.Pen Drawn => _pen;
    public PenLineJoin LineJoin { set => _pen.LineJoin = value; }
    public IDashStyle? DashStyle { set => _pen.DashStyle = value; }
    // Avalonia has one cap for both ends and no triangle; a tapered end draws flat.
    public PenLineCap StartLineCap { set { if (value == PenLineCap.Round) _pen.LineCap = Avalonia.Media.PenLineCap.Round; } }
    public PenLineCap EndLineCap { set { if (value == PenLineCap.Round) _pen.LineCap = Avalonia.Media.PenLineCap.Round; } }
}
public sealed class DrawingContext(Avalonia.Media.DrawingContext dc) : IDisposable
{
    public void Dispose()
    {
        while (_pushed.Count > 0) _pushed.Pop().Dispose();
        dc.Dispose();
    }
    private readonly Stack<Avalonia.Media.DrawingContext.PushedState> _pushed = [];
    public static implicit operator DrawingContext(Avalonia.Media.DrawingContext dc) => new(dc);
    public void DrawEllipse(IBrush? fill, Pen? pen, Point at, double rx, double ry) => dc.DrawEllipse(fill, (Avalonia.Media.Pen?)pen, at, rx, ry);
    public void DrawGeometry(IBrush? fill, Pen? pen, Geometry geometry) => dc.DrawGeometry(fill, (Avalonia.Media.Pen?)pen, geometry);
    public void DrawLine(Pen pen, Point a, Point b) => dc.DrawLine(pen.Drawn, a, b);
    public void DrawRectangle(IBrush? fill, Pen? pen, Rect area) => dc.DrawRectangle(fill, (Avalonia.Media.Pen?)pen, area);
    public void DrawRoundedRectangle(IBrush? fill, Pen? pen, Rect area, double rx, double ry) => dc.DrawRectangle(fill, (Avalonia.Media.Pen?)pen, area, rx, ry);
    /// <summary>WPF fades everything drawn under this as one picture. Avalonia's PushOpacity fades each stroke on its
    /// own, so overlaps build up; a mask makes it one layer.</summary>
    public void PushOpacity(double opacity) => _pushed.Push(PushLayer(dc, opacity));
    internal static Avalonia.Media.DrawingContext.PushedState PushLayer(Avalonia.Media.DrawingContext dc, double opacity) =>
        dc.PushOpacityMask(new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Avalonia.Media.Colors.Black, opacity), new Rect(-20000, -20000, 60000, 60000));
    public void DrawGlyphRun(IBrush brush, GlyphRun run) => dc.DrawGlyphRun(brush, run.Run);
    public void DrawText(Avalonia.Media.FormattedText text, Point at) => dc.DrawText(text, at);
    /// <summary>This records into a DrawingGroup, where Avalonia throws for a picture. A brush that fills the
    /// same area is recorded instead, and comes out pixel for pixel the same.</summary>
    internal bool Recorded { get; init; }
    public void DrawImage(IImage image, Rect area)
    {
        if (Recorded && image is Avalonia.Media.IImageBrushSource picture)
            dc.DrawRectangle(new Avalonia.Media.ImageBrush(picture) { Stretch = Avalonia.Media.Stretch.Fill }, null, area);
        else dc.DrawImage(image, area);
    }
    public void DrawDrawing(Avalonia.Media.Drawing drawing) => drawing.Draw(dc);
    /// <summary>WPF sets scaling on a drawing group; Avalonia pushes it for what is drawn next, until Pop.</summary>
    public void PushBitmapScaling(BitmapScalingMode mode) => _pushed.Push(dc.PushRenderOptions(new Avalonia.Media.RenderOptions
    {
        BitmapInterpolationMode = mode == BitmapScalingMode.NearestNeighbor ? Avalonia.Media.Imaging.BitmapInterpolationMode.None : Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality,
    }));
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
    private void End() { if (_open) ctx.EndFigure(_closed); _open = false; }
    public void Dispose() { End(); ctx.Dispose(); }
}

public enum BitmapScalingMode { NearestNeighbor, HighQuality }
public readonly record struct Int32Rect(int X, int Y, int Width, int Height);
public abstract record PathSegment { internal abstract void Draw(Avalonia.Media.StreamGeometryContext ctx); }
public sealed record BezierSegment(Point First, Point Second, Point To, bool Stroked) : PathSegment
{ internal override void Draw(Avalonia.Media.StreamGeometryContext ctx) => ctx.CubicBezierTo(First, Second, To, Stroked); }
public sealed record ArcSegment(Point To, Size Radius, double Angle, bool Large, SweepDirection Sweep, bool Stroked) : PathSegment
{ internal override void Draw(Avalonia.Media.StreamGeometryContext ctx) => ctx.ArcTo(To, Radius, Angle * Math.PI / 180, Large, Sweep, Stroked); }
public sealed record LineSegment(Point To, bool Stroked) : PathSegment
{ internal override void Draw(Avalonia.Media.StreamGeometryContext ctx) => ctx.LineTo(To, Stroked); }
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
    public void Freeze() => Draw(Figures);
    public PathGeometry(IEnumerable<PathFigure> figures) => Draw(figures);
    private void Draw(IEnumerable<PathFigure> figures)
    {
        using var ctx = Open();
        foreach (var figure in figures)
        {
            ctx.BeginFigure(figure.StartPoint, figure.IsFilled);
            foreach (var segment in figure.Segments) segment.Draw(ctx);
            ctx.EndFigure(figure.IsClosed);
        }
    }
}

public enum MessageBoxButton { OK, YesNo }
public enum MessageBoxImage { None, Information, Question, Warning, Error }
public enum MessageBoxResult { No, Yes }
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
        WaylandInput.KeepRunning();
        Dispatcher.UIThread.PushFrame(frame);
        return result;
    }
}
