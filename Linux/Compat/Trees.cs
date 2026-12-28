// Logical tree, templates made in code, cursors, focus and the app object, as the shared files ask for them.
using Avalonia.Layout;
using System.Windows;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Templates;
using Avalonia.LogicalTree;

namespace KillerFamily.Compat;

public static class LogicalTreeHelper
{
    public static AvaloniaObject? GetParent(AvaloniaObject child) => (child as StyledElement)?.Parent;
    public static System.Collections.IEnumerable GetChildren(AvaloniaObject parent) => parent is ILogical logical ? logical.LogicalChildren.ToList() : Array.Empty<object>();
}

/// <summary>A cursor from a .cur file, or one of the system's.</summary>
public sealed class Cursor : Avalonia.Input.Cursor
{
    public Cursor(StandardCursorType type) : base(type) { }
    public Cursor(Avalonia.Media.Imaging.Bitmap picture, PixelPoint hotSpot) : base(picture, hotSpot) { }
    public Cursor(Stream file) : this(Bytes(file)) { }
    private Cursor(byte[] file) : base(new Avalonia.Media.Imaging.Bitmap(new MemoryStream(AsIcon(file))), new PixelPoint(BitConverter.ToUInt16(file, 10), BitConverter.ToUInt16(file, 12))) { }
    private static byte[] Bytes(Stream s) { using var m = new MemoryStream(); s.CopyTo(m); return m.ToArray(); }
    // The same file layout as an icon, with the hotspot where an icon keeps its planes and depth.
    private static byte[] AsIcon(byte[] file) { var icon = (byte[])file.Clone(); icon[2] = 1; icon[10] = 1; icon[11] = 0; icon[12] = 32; icon[13] = 0; return icon; }
}

/// <summary>A template built in code from a small tree of elements.</summary>
public sealed class FrameworkElementFactory(Type type, string? name = null)
{
    private readonly List<(AvaloniaProperty Property, object? Value)> _values = [];
    private readonly List<FrameworkElementFactory> _children = [];
    public void SetValue(AvaloniaProperty property, object? value) => _values.Add((property, value));
    public void SetResourceReference(AvaloniaProperty property, object key) => _values.Add((property, new DynamicResourceExtension(key)));
    public string? Name { get; set; } = name;
    private readonly List<(AvaloniaProperty Property, string Path)> _bound = [];
    public void SetBinding(AvaloniaProperty property, Binding binding) => _bound.Add((property, binding.Path));
    public void AppendChild(FrameworkElementFactory child) => _children.Add(child);
    internal Avalonia.Controls.Control Build(TemplatedControl owner, NameScope names)
    {
        Avalonia.Controls.Control made = type == typeof(Border) ? new Border() : type == typeof(Grid) ? new Grid() : type == typeof(TextBlock) ? new TextBlock()
            : type == typeof(DockPanel) ? new DockPanel() : type == typeof(StackPanel) ? new StackPanel()
            : type == typeof(KillerFamily.Controls.InputContentHost) ? TextHost(new KillerFamily.Controls.InputContentHost(), owner, names)
            : type == typeof(ScrollViewer) ? _children.Count > 0 ? new ScrollViewer() : TextHost(new ScrollViewer(), owner, names)
            : type == typeof(Avalonia.Controls.Presenters.ItemsPresenter) ? new Avalonia.Controls.Presenters.ItemsPresenter { [!Avalonia.Controls.Presenters.ItemsPresenter.ItemsPanelProperty] = owner[!ItemsControl.ItemsPanelProperty] }
            : type == typeof(KillerFamily.Accessibility.FocusRing) ? new KillerFamily.Accessibility.FocusRing()
            : type == typeof(ContentPresenter) ? new ContentPresenter() : throw new NotSupportedException(type.Name);
        if (Name != null) { names.Register(Name, made); if (made.Name == null) made.Name = Name; }
        // WPF's presenter finds its templated parent's content by itself.
        if (made is ContentPresenter presenter)
        {
            presenter.Bind(ContentPresenter.ContentProperty, new Avalonia.Data.TemplateBinding(ContentControl.ContentProperty));
            presenter.Bind(ContentPresenter.ContentTemplateProperty, new Avalonia.Data.TemplateBinding(ContentControl.ContentTemplateProperty));
        }
        // At the template's own priority, so a trigger can stand over a value and give it back.
        foreach (var (property, value) in _values)
        {
            if (value is TemplateBindingExtension from) made.Bind(property, owner.GetObservable(from.Property), Avalonia.Data.BindingPriority.Template);
            else ControlTemplate.Put(made, property, value, Avalonia.Data.BindingPriority.Template);
        }
        foreach (var (property, path) in _bound) made.Bind(property, owner.GetObservable(AvaloniaPropertyRegistry.Instance.FindRegistered(owner, path)!), Avalonia.Data.BindingPriority.Template);
        foreach (var child in _children)
        {
            var inner = child.Build(owner, names);
            if (made is Decorator box) box.Child = inner; else if (made is ScrollViewer viewer) viewer.Content = inner; else ((Panel)made).Children.Add(inner);
        }
        return made;
    }
    /// <summary>A text box's content host: the toolkit draws the text in a presenter it finds by name.</summary>
    private static ScrollViewer TextHost(ScrollViewer host, TemplatedControl owner, NameScope names)
    {
        var text = new Avalonia.Controls.Presenters.TextPresenter { Name = "PART_TextPresenter" };
        (AvaloniaProperty To, AvaloniaProperty From)[] same = [
            (Avalonia.Controls.Presenters.TextPresenter.TextProperty, Avalonia.Controls.TextBox.TextProperty), (Avalonia.Controls.Presenters.TextPresenter.CaretIndexProperty, Avalonia.Controls.TextBox.CaretIndexProperty),
            (Avalonia.Controls.Presenters.TextPresenter.SelectionStartProperty, Avalonia.Controls.TextBox.SelectionStartProperty), (Avalonia.Controls.Presenters.TextPresenter.SelectionEndProperty, Avalonia.Controls.TextBox.SelectionEndProperty),
            (Avalonia.Controls.Presenters.TextPresenter.CaretBrushProperty, Avalonia.Controls.TextBox.CaretBrushProperty),
            (Avalonia.Controls.Presenters.TextPresenter.TextWrappingProperty, Avalonia.Controls.TextBox.TextWrappingProperty), (Avalonia.Controls.Presenters.TextPresenter.TextAlignmentProperty, Avalonia.Controls.TextBox.TextAlignmentProperty),
            (Avalonia.Controls.Presenters.TextPresenter.SelectionForegroundBrushProperty, Avalonia.Controls.TextBox.SelectionForegroundBrushProperty),
            (Avalonia.Controls.Presenters.TextPresenter.PasswordCharProperty, Avalonia.Controls.TextBox.PasswordCharProperty), (Avalonia.Controls.Presenters.TextPresenter.RevealPasswordProperty, Avalonia.Controls.TextBox.RevealPasswordProperty)];
        foreach (var (to, from) in same) text.Bind(to, new Avalonia.Data.TemplateBinding(from));
        text.Bind(Avalonia.Controls.Presenters.TextPresenter.SelectionBrushProperty, new Avalonia.Data.MultiBinding
        {
            Converter = Wpf.SelectionFill,
            Bindings = { owner.GetObservable(Avalonia.Controls.TextBox.SelectionBrushProperty).ToBinding(), owner.GetObservable(Wpf.SelectionOpacityProperty).ToBinding() }
        });
        text.Bind(Avalonia.Layout.Layoutable.VerticalAlignmentProperty, new Avalonia.Data.TemplateBinding(Avalonia.Controls.TextBox.VerticalContentAlignmentProperty));
        if (host is KillerFamily.Controls.InputContentHost field) field.Hold(text, owner);
        else
        {
            text.Margin = new Thickness(2, 0);   // the room WPF's own text view keeps, inside the padding its template sets
            // WPF's text box hides its bars unless it is told otherwise.
            foreach (var bar in new[] { ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollViewer.HorizontalScrollBarVisibilityProperty })
                host.SetValue(bar, owner.IsSet(bar) ? owner.GetValue(bar) : ScrollBarVisibility.Hidden);
        }
        (host.Name, host.Content) = ("PART_ScrollViewer", text);
        names.Register("PART_TextPresenter", text);
        names.Register("PART_ScrollViewer", host);
        return host;
    }
}

public sealed class DynamicResourceExtension(object key) { public object Key => key; }
public sealed class TemplateBindingExtension(AvaloniaProperty property) { public AvaloniaProperty Property => property; }
public sealed class Setter(AvaloniaProperty property, object? value, string? targetName = null)
{
    public AvaloniaProperty Property => property;
    public object? Value => value;
    public string? TargetName { get; set; } = targetName;
}
/// <summary>One thing a trigger waits for: a property of the control, or of a named part of its template.</summary>
public sealed class Condition
{
    public Condition(AvaloniaProperty property, object? value) => (Property, Value) = (property, value);
    public Condition(Binding binding, object? value) => (Path, Part, Value) = (binding.Path, binding.ElementName, value);
    internal AvaloniaProperty? Property { get; }
    internal string? Path { get; }
    internal string? Part { get; }
    internal object? Value { get; }
}
public abstract class TriggerBase
{
    public List<Setter> Setters { get; } = [];
    internal abstract IEnumerable<Condition> Waits { get; }
}
public sealed class Trigger : TriggerBase
{
    public AvaloniaProperty? Property { get; set; }
    public object? Value { get; set; }
    internal override IEnumerable<Condition> Waits => [new(Property!, Value)];
}
public sealed class MultiTrigger : TriggerBase { public List<Condition> Conditions { get; } = []; internal override IEnumerable<Condition> Waits => Conditions; }
public sealed class MultiDataTrigger : TriggerBase { public List<Condition> Conditions { get; } = []; internal override IEnumerable<Condition> Waits => Conditions; }
public sealed class ControlTemplate(Type targetType) : IControlTemplate
{
    public Type TargetType => targetType;
    public FrameworkElementFactory? VisualTree { get; set; }
    public List<TriggerBase> Triggers { get; } = [];
    public void Seal() { }
    public TemplateResult<Avalonia.Controls.Control> Build(Avalonia.Controls.Primitives.TemplatedControl owner)
    {
        var names = new NameScope();
        var root = VisualTree!.Build(owner, names);
        if (Triggers.Count > 0) Run(owner, root, names);
        return new(root, names);
    }

    /// <summary>Sets a value, or follows a theme resource, at a priority that can be taken back.</summary>
    internal static IDisposable? Put(AvaloniaObject on, AvaloniaProperty property, object? value, Avalonia.Data.BindingPriority priority) =>
        value is DynamicResourceExtension theme ? on.Bind(property, new Themed(((IResourceHost)on).GetResourceObservable(theme.Key), property), priority) : on.SetValue(property, value, priority);
    private sealed class Themed(IObservable<object?> resource, AvaloniaProperty property) : IObservable<object?>
    {
        public IDisposable Subscribe(IObserver<object?> to) => resource.Subscribe(new Fitting(to, property));
        private sealed class Fitting(IObserver<object?> to, AvaloniaProperty property) : IObserver<object?>
        {
            public void OnCompleted() => to.OnCompleted();
            public void OnError(Exception error) => to.OnError(error);
            public void OnNext(object? value)
            {
                if (value is NullResource) value = null;
                to.OnNext((value == null ? property.PropertyType.IsValueType : !property.PropertyType.IsInstanceOfType(value)) ? AvaloniaProperty.UnsetValue : value);
            }
        }
    }

    /// <summary>Every trigger that matches applies and the last one written wins, as in WPF. They run while the template is on screen.</summary>
    private void Run(Avalonia.Controls.Primitives.TemplatedControl owner, Avalonia.Controls.Control root, NameScope names)
    {
        AvaloniaObject Part(string? name) => name == null ? owner : (AvaloniaObject)names.Find(name)!;
        var triggers = Triggers.Select(t => (Waits: t.Waits.Select(w =>
        {
            var on = Part(w.Part);
            var property = w.Property ?? AvaloniaPropertyRegistry.Instance.FindRegistered(on, w.Path!)!;
            // WPF's IsEnabled already counts the parents.
            return (On: on, Property: property == InputElement.IsEnabledProperty ? InputElement.IsEffectivelyEnabledProperty : property, w.Value);
        }).ToArray(), t.Setters)).ToArray();
        var set = new Dictionary<(AvaloniaObject On, AvaloniaProperty Property), (object? Value, IDisposable? Link)>();
        void Apply()
        {
            var next = new Dictionary<(AvaloniaObject On, AvaloniaProperty Property), object?>();
            foreach (var (waits, setters) in triggers)
                if (waits.All(w => Equals(w.On.GetValue(w.Property), w.Value))) foreach (var s in setters) next[(Part(s.TargetName), s.Property)] = s.Value;
            foreach (var key in set.Keys.Where(k => !next.TryGetValue(k, out var value) || !Equals(value, set[k].Value)).ToList()) { set[key].Link?.Dispose(); set.Remove(key); }
            foreach (var (key, value) in next) if (!set.ContainsKey(key)) set[key] = (value, Put(key.On, key.Property, value, Avalonia.Data.BindingPriority.StyleTrigger));
        }
        var watched = triggers.SelectMany(t => t.Waits).Select(w => w.Property).ToHashSet();
        var sources = triggers.SelectMany(t => t.Waits).Select(w => w.On).Distinct().ToList();
        EventHandler<AvaloniaPropertyChangedEventArgs> changed = (_, e) => { if (watched.Contains(e.Property)) Apply(); };
        root.AttachedToVisualTree += (_, _) => { foreach (var s in sources) { s.PropertyChanged -= changed; s.PropertyChanged += changed; } Apply(); };
        root.DetachedFromVisualTree += (_, _) =>
        {
            foreach (var s in sources) s.PropertyChanged -= changed;
            foreach (var (_, link) in set.Values) link?.Dispose();
            set.Clear();
        };
    }
}

public static class FocusManager
{
    /// <summary>Avalonia has no second, remembered focus per scope: the caller's own Focus() is the whole job.</summary>
    public static void SetFocusedElement(AvaloniaObject scope, Avalonia.Input.IInputElement? element) { }
    public static AvaloniaObject GetFocusScope(AvaloniaObject element) => element;
}
public enum LineStackingStrategy { MaxHeight, BlockLineHeight }
public sealed record StreamResourceInfo(Stream Stream);

/// <summary>The app's merged dictionaries as WPF types them.</summary>
public sealed class MergedDictionaries(IList<Avalonia.Controls.IResourceProvider> list) : System.Collections.ObjectModel.Collection<System.Windows.ResourceDictionary>(new Typed(list))
{
    private sealed class Typed(IList<Avalonia.Controls.IResourceProvider> list) : IList<System.Windows.ResourceDictionary>
    {
        private static readonly System.Windows.ResourceDictionary Other = [];
        private static System.Windows.ResourceDictionary As(Avalonia.Controls.IResourceProvider p) => p as System.Windows.ResourceDictionary ?? Other;
        public System.Windows.ResourceDictionary this[int i] { get => As(list[i]); set => list[i] = value; }
        public int Count => list.Count;
        public bool IsReadOnly => false;
        public int IndexOf(System.Windows.ResourceDictionary item) => list.IndexOf(item);
        public void Insert(int i, System.Windows.ResourceDictionary item) => list.Insert(i, item);
        public void RemoveAt(int i) => list.RemoveAt(i);
        public void Add(System.Windows.ResourceDictionary item) => list.Add(item);
        public void Clear() => list.Clear();
        public bool Contains(System.Windows.ResourceDictionary item) => list.Contains(item);
        public void CopyTo(System.Windows.ResourceDictionary[] to, int at) { foreach (var d in this) to[at++] = d; }
        public bool Remove(System.Windows.ResourceDictionary item) => list.Remove(item);
        public IEnumerator<System.Windows.ResourceDictionary> GetEnumerator() => list.Select(As).GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}

public static class TreeExtensions
{
    private static IClassicDesktopStyleApplicationLifetime? Desktop(Avalonia.Application app) => app.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
    extension(Avalonia.Application app)
    {
        public ShutdownMode ShutdownMode { get => Desktop(app)?.ShutdownMode ?? ShutdownMode.OnLastWindowClose; set { if (Desktop(app) is { } desktop) desktop.ShutdownMode = value; } }
        public Avalonia.Threading.Dispatcher Dispatcher => Avalonia.Threading.Dispatcher.UIThread;
        public static StreamResourceInfo? GetResourceStream(Uri uri)
        {
            var at = new Uri("avares://KillerPDF/" + uri.OriginalString.Replace("pack://application:,,,/", "").TrimStart('/').Replace("KillerPDF;component/", ""));
            return Avalonia.Platform.AssetLoader.Exists(at) ? new(Avalonia.Platform.AssetLoader.Open(at)) : null;
        }
    }
    extension(TextBlock text) { public LineStackingStrategy LineStackingStrategy { get => LineStackingStrategy.BlockLineHeight; set => text.ClipToBounds = false; } }   // letters may stand taller than a set line
    extension(Point p) { public double Length => Math.Sqrt(p.X * p.X + p.Y * p.Y); }
    extension(Avalonia.Input.KeyEventArgs e) { public Avalonia.Input.Key SystemKey => e.Key; }
    extension(Avalonia.Controls.Control e)
    {
        public bool MoveFocus(System.Windows.Input.TraversalRequest request)
        {
            if (request.Direction >= System.Windows.Input.FocusNavigationDirection.Left) return MoveAcross(e, request.Direction);
            var stops = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(e).OfType<Avalonia.Controls.Control>().Where(c => c.Focusable && c.IsEffectivelyEnabled && c.IsEffectivelyVisible && c.IsTabStop).ToList();
            int at = stops.FindIndex(c => c.IsFocused);
            var next = request.Direction switch
            {
                System.Windows.Input.FocusNavigationDirection.First => stops.FirstOrDefault(),
                System.Windows.Input.FocusNavigationDirection.Previous => at > 0 ? stops[at - 1] : stops.LastOrDefault(),
                _ => at + 1 < stops.Count ? stops[at + 1] : stops.FirstOrDefault(),
            };
            return next?.Focus() == true;
        }
        public static AvaloniaProperty VisibilityProperty => Wpf.VisibilityProperty;
    }
    /// <summary>To the nearest one on that side on the screen, among what scrolls together with it.</summary>
    private static bool MoveAcross(Avalonia.Controls.Control from, System.Windows.Input.FocusNavigationDirection way)
    {
        if (Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<Avalonia.Controls.ScrollViewer>(from) is not { } area) return false;
        static Point Middle(Avalonia.Controls.Control c) => c.PointToScreen(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2));
        Point start = Middle(from);
        (double Along, double Aside) Away(Avalonia.Controls.Control c)
        {
            Point at = Middle(c);
            double x = at.X - start.X, y = at.Y - start.Y;
            return way switch
            {
                System.Windows.Input.FocusNavigationDirection.Left => (-x, Math.Abs(y)),
                System.Windows.Input.FocusNavigationDirection.Right => (x, Math.Abs(y)),
                System.Windows.Input.FocusNavigationDirection.Up => (-y, Math.Abs(x)),
                _ => (y, Math.Abs(x)),
            };
        }
        return Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(area).OfType<Avalonia.Controls.Control>()
            .Where(c => c != from && c.Focusable && c.IsEffectivelyEnabled && c.IsEffectivelyVisible && c.IsTabStop)
            .Select(c => (Stop: c, Off: Away(c))).Where(c => c.Off.Along > 4 && c.Off.Along >= c.Off.Aside / 2)
            .OrderBy(c => c.Off.Along + 2 * c.Off.Aside).FirstOrDefault().Stop?.Focus(Avalonia.Input.NavigationMethod.Directional) == true;
    }
    extension(Avalonia.Controls.ToolTip tip)
    {
        public EventHook<EventArgs> Opened { get => Open(tip, "tipopen", true); set { } }
        public EventHook<EventArgs> Closed { get => Open(tip, "tipclosed", false); set { } }
    }
    private static EventHook<EventArgs> Open(Avalonia.Controls.ToolTip tip, string name, bool opened) => new(tip, name, handler =>
    {
        void On(object? s, VisualTreeAttachmentEventArgs a) => handler(s!, EventArgs.Empty);
        if (opened) { tip.AttachedToVisualTree += On; return () => tip.AttachedToVisualTree -= On; }
        tip.DetachedFromVisualTree += On; return () => tip.DetachedFromVisualTree -= On;
    });

    /// <summary>Keeps what WPF tracks by itself: the modifiers, the last kind of input, and the window that has the keyboard.</summary>
    internal static void TrackInput()
    {
        HeldKeys.Start();
        // A menu drawn inside the window instead of in one of its own keeps its keys to itself, so its host is asked too. An event that passes both counts once.
        KeyEventArgs? pressed = null;
        Avalonia.Controls.ComboBox? open = null;
        Avalonia.Controls.ComboBox.IsDropDownOpenProperty.Changed.AddClassHandler<Avalonia.Controls.ComboBox>((box, _) => { if (box.IsDropDownOpen) open = box; else if (open == box) open = null; });
        void Press(KeyEventArgs e)
        {
            if (ReferenceEquals(pressed, e)) return;
            pressed = e; Keyboard.Repeating = HeldKeys.Pressed(e.Key); Keyboard.Modifiers = HeldKeys.With(e); Keyboard.UsedLast = true;
            if (e.Key == Key.Escape && open is { } list) { list.IsDropDownOpen = false; list.Focus(); e.Handled = true; }   // Escape closes an open list, not the dialog it is in
        }
        void Release(KeyEventArgs e) { HeldKeys.Released(e.Key); Keyboard.Modifiers = HeldKeys.With(e); }
        InputElement.KeyDownEvent.AddClassHandler<TopLevel>((top, e) => { Press(e); Keyboard.Root = top; }, RoutingStrategies.Tunnel, true);
        InputElement.KeyDownEvent.AddClassHandler<Avalonia.Controls.Primitives.OverlayPopupHost>((_, e) => Press(e), RoutingStrategies.Tunnel, true);
        InputElement.KeyUpEvent.AddClassHandler<TopLevel>((_, e) => Release(e), RoutingStrategies.Tunnel, true);
        InputElement.KeyUpEvent.AddClassHandler<Avalonia.Controls.Primitives.OverlayPopupHost>((_, e) => Release(e), RoutingStrategies.Tunnel, true);
        InputElement.PointerPressedEvent.AddClassHandler<TopLevel>((top, e) => { Keyboard.Modifiers = e.KeyModifiers; Keyboard.UsedLast = false; Keyboard.Root = top; PointerCapture.Remember(e); }, RoutingStrategies.Tunnel, true);
    }
}
