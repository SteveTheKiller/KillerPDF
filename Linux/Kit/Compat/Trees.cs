// Logical tree, templates made in code, cursors, focus and the app object, as the shared files ask for them.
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

public sealed record TemplateBindingExtension(AvaloniaProperty Property);
/// <summary>A template built in code from a small tree of elements.</summary>
public sealed class FrameworkElementFactory(Type type)
{
    private readonly List<(AvaloniaProperty Property, object? Value)> _values = [];
    private readonly List<FrameworkElementFactory> _children = [];
    public void SetValue(AvaloniaProperty property, object? value) => _values.Add((property, value));
    public void AppendChild(FrameworkElementFactory child) => _children.Add(child);
    internal Avalonia.Controls.Control Build()
    {
        Avalonia.Controls.Control made = type == typeof(Border) ? new Border() : type == typeof(Grid) ? new Grid() : type == typeof(TextBlock) ? new TextBlock()
            : type == typeof(ContentPresenter) ? new ContentPresenter() : throw new NotSupportedException(type.Name);
        // WPF's presenter finds its templated parent's content by itself.
        if (made is ContentPresenter presenter)
        {
            presenter.Bind(ContentPresenter.ContentProperty, new Avalonia.Data.TemplateBinding(ContentControl.ContentProperty));
            presenter.Bind(ContentPresenter.ContentTemplateProperty, new Avalonia.Data.TemplateBinding(ContentControl.ContentTemplateProperty));
        }
        foreach (var (property, value) in _values) { if (value is TemplateBindingExtension from) made.Bind(property, new Avalonia.Data.TemplateBinding(from.Property)); else made.SetValue(property, value); }
        foreach (var child in _children) { if (made is Decorator box) box.Child = child.Build(); else ((Panel)made).Children.Add(child.Build()); }
        return made;
    }
}
public sealed class ControlTemplate(Type targetType) : IControlTemplate
{
    public Type TargetType => targetType;
    public FrameworkElementFactory? VisualTree { get; set; }
    internal Func<Avalonia.Controls.Primitives.TemplatedControl, Avalonia.Controls.Control>? Make { get; init; }
    public TemplateResult<Avalonia.Controls.Control> Build(Avalonia.Controls.Primitives.TemplatedControl owner) => new(Make?.Invoke(owner) ?? VisualTree!.Build(), new NameScope());
}

public static class FocusManager
{
    /// <summary>Avalonia has no second, remembered focus per scope: the caller's own Focus() is the whole job.</summary>
    public static void SetFocusedElement(AvaloniaObject scope, Avalonia.Input.IInputElement element) { }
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
    extension(TextBlock text) { public LineStackingStrategy LineStackingStrategy { get => LineStackingStrategy.BlockLineHeight; set { } } }
    extension(Point p) { public double Length => Math.Sqrt(p.X * p.X + p.Y * p.Y); }
    extension(Avalonia.Input.KeyEventArgs e) { public Avalonia.Input.Key SystemKey => e.Key; }
    extension(Avalonia.Controls.Control e)
    {
        public bool MoveFocus(System.Windows.Input.TraversalRequest request)
        {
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
    extension(Avalonia.Controls.Primitives.RangeBase range)
    {
        /// <summary>WPF's ValueChanged, with the old and the new value. Avalonia's event of that name hands out other arguments.</summary>
        public EventHook<RoutedPropertyChangedEventArgs<double>> ValueMoved
        {
            get => new(range, "value", handler =>
            {
                void On(object? s, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs a) => handler(s!, new(a.OldValue, a.NewValue));
                range.ValueChanged += On; return () => range.ValueChanged -= On;
            });
            set { }
        }
    }
    extension(Avalonia.Controls.TreeView tree)
    {
        public EventHook<RoutedPropertyChangedEventArgs<object>> SelectedItemChanged
        {
            get => new(tree, "treeitem", handler =>
            {
                void On(object? s, SelectionChangedEventArgs a) => handler(s!, new(a.RemovedItems.Count > 0 ? a.RemovedItems[0]! : null!, tree.SelectedItem!));
                tree.SelectionChanged += On; return () => tree.SelectionChanged -= On;
            });
            set { }
        }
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

    // The key events already counted. Marked on the event itself, weakly, so a key raised while another is still on its
    // way can't make the first one count twice, and a finished event isn't kept alive.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<KeyEventArgs, object> Counted = new();

    private static bool First(KeyEventArgs e)
    {
        if (Counted.TryGetValue(e, out _)) return false;
        Counted.Add(e, e);
        return true;
    }

    /// <summary>Keeps what WPF tracks by itself: the modifiers, the last kind of input, and the window that has the keyboard.</summary>
    internal static void TrackInput()
    {
        HeldKeys.Start();
        // Keys are read at the first element of their route, once each. A popup drawn in the window (a card, a menu)
        // starts its route at its own host, not at the window, so a TopLevel handler never saw keys pressed in one, and
        // a letter after Alt+Space still read as Alt+letter.
        // The window is taken at every stop: the first one can be a host above any window.
        InputElement.KeyDownEvent.AddClassHandler<InputElement>((at, e) =>
        {
            Keyboard.Root = TopLevel.GetTopLevel(at) ?? Keyboard.Root;
            if (!First(e)) return;
            Keyboard.Repeating = HeldKeys.Pressed(e.Key); Keyboard.Modifiers = HeldKeys.With(e); Keyboard.UsedLast = true;
        }, RoutingStrategies.Tunnel, true);
        InputElement.KeyUpEvent.AddClassHandler<InputElement>((_, e) =>
        {
            if (!First(e)) return;
            HeldKeys.Released(e.Key); Keyboard.Modifiers = HeldKeys.With(e);
        }, RoutingStrategies.Tunnel, true);
        InputElement.PointerPressedEvent.AddClassHandler<TopLevel>((top, e) => { Keyboard.Modifiers = e.KeyModifiers; Keyboard.UsedLast = false; Keyboard.Root = top; PointerCapture.Remember(e); }, RoutingStrategies.Tunnel, true);
        // A button is down until it comes up again, also over something that asks for no mouse events.
        InputElement.PointerReleasedEvent.AddClassHandler<TopLevel>((_, e) => PointerCapture.Remember(e), RoutingStrategies.Tunnel, true);
        // Ctrl can go down, or up, while another window has the keyboard, so the wheel and a move bring their own.
        InputElement.PointerWheelChangedEvent.AddClassHandler<TopLevel>((_, e) => Keyboard.Modifiers = e.KeyModifiers, RoutingStrategies.Tunnel, true);
        InputElement.PointerMovedEvent.AddClassHandler<TopLevel>((_, e) => Keyboard.Modifiers = e.KeyModifiers, RoutingStrategies.Tunnel, true);
    }
}
