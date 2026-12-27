// Types the shared files name in full (System.Windows.X), plus the namespaces their usings need.
using Avalonia.Markup.Xaml;
using Avalonia.VisualTree;

namespace System.Windows
{
    public enum Visibility { Visible, Hidden, Collapsed }
    /// <summary>Linux has no system highlight to read, so this is Windows' own default blue.</summary>
    public static class SystemColors
    {
        public static Color HighlightColor => Color.FromRgb(0x00, 0x78, 0xD7);
        public static IBrush HighlightBrush { get; } = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(HighlightColor);
        public static IBrush HighlightTextBrush => Avalonia.Media.Brushes.White;
        public static IBrush WindowTextBrush => Avalonia.Media.Brushes.Black;
    }
    public static class Application { public static Avalonia.Application? Current => Avalonia.Application.Current; }
    public static class FlowDirection { public const Avalonia.Media.FlowDirection LeftToRight = Avalonia.Media.FlowDirection.LeftToRight, RightToLeft = Avalonia.Media.FlowDirection.RightToLeft; }
    public static class FontWeights
    {
        public static FontWeight Normal => FontWeight.Normal;
        public static FontWeight Medium => FontWeight.Medium;
        public static FontWeight SemiBold => FontWeight.SemiBold;
        public static FontWeight Bold => FontWeight.Bold;
    }

    public static class FontStyles { public static FontStyle Normal => FontStyle.Normal; public static FontStyle Italic => FontStyle.Italic; }
    public static class FontStretches { public static FontStretch Normal => FontStretch.Normal; }
    public readonly record struct DpiScale(double PixelsPerDip) { public double DpiScaleX => PixelsPerDip; public double DpiScaleY => PixelsPerDip; }

    /// <summary>High contrast is the desktop portal's contrast setting (DesktopContrast), off until the app watches it.</summary>
    public static class SystemParameters
    {
        public static bool HighContrast => KillerFamily.Accessibility.DesktopContrast.High;
        /// <summary>Windows' wheel and drag settings; on Linux, the desktop's own (DesktopInput).</summary>
        public static int WheelScrollLines => KillerFamily.Accessibility.DesktopInput.Current.WheelLines;
        /// <summary>Windows' animation effects switch; on Linux, the desktop's own (DesktopMotion).</summary>
        public static bool ClientAreaAnimation => !KillerFamily.Accessibility.DesktopMotion.Reduced;
        public static double VerticalScrollBarWidth => 17;
        public static Rect WorkArea => Application.Current is { } app && app.MainWindow is { } main && (main.Screens.ScreenFromWindow(main) ?? main.Screens.Primary) is { } screen
            ? screen.WorkingArea.ToRect(screen.Scaling) : new(0, 0, 1920, 1080);
        public static double HorizontalScrollBarHeight => 17;
        public static double MinimumHorizontalDragDistance => KillerFamily.Accessibility.DesktopInput.Current.DragDistance;
        public static double MinimumVerticalDragDistance => KillerFamily.Accessibility.DesktopInput.Current.DragDistance;
        // Any saved place is taken: Wayland places windows itself, and on X11 WorkAreaFit brings back one that opens out
        // of reach. A saved size that is too big is cut down once the window knows its screen (Window.FitScreen).
        public static double VirtualScreenLeft => -100000;
        public static double VirtualScreenTop => -100000;
        public static double VirtualScreenWidth => 200000;
        public static double VirtualScreenHeight => 200000;
        /// <summary>Raised when <see cref="HighContrast"/> changes, as WPF raises it for a Windows contrast theme.</summary>
        public static event ComponentModel.PropertyChangedEventHandler? StaticPropertyChanged;
        internal static void Changed(string name) => StaticPropertyChanged?.Invoke(null, new ComponentModel.PropertyChangedEventArgs(name));
    }

    /// <summary>A resource dictionary with WPF's Source, Contains and null-on-missing indexer.</summary>
    public class ResourceDictionary : Avalonia.Controls.ResourceDictionary
    {
        private Uri? _source;
        public Uri? Source
        {
            get => _source;
            set
            {
                _source = value;
                if (value == null) { Clear(); return; }
                var source = Load(value.OriginalString.Replace("pack://application:,,,/", "").TrimStart('/').Replace("KillerPDF;component/", ""));
                foreach (object key in source.Keys.ToList())
                    this[key] = source.TryGetResource(key, null, out var item) && item is not NullResource ? item : null;
            }
        }
        /// <summary>A dictionary compiled into the app, by its path in the project.</summary>
        public static Avalonia.Controls.ResourceDictionary Load(string path) =>
            TryLoad(null, null, "avares://KillerPDF/" + path) as Avalonia.Controls.ResourceDictionary ?? throw new IOException(path);   // as WPF reports a missing file
        // The method Avalonia writes into the app for its compiled XAML. AvaloniaXamlLoader.Load looks it up by name while the
        // app runs, which a native build can't follow. Named here, the build sees what is used and keeps it.
        [Runtime.CompilerServices.UnsafeAccessor(Runtime.CompilerServices.UnsafeAccessorKind.StaticMethod, Name = "TryLoad")]
        private static extern object? TryLoad([Runtime.CompilerServices.UnsafeAccessorType("CompiledAvaloniaXaml.!XamlLoader")] object? loader, IServiceProvider? services, string uri);
        public bool Contains(object key) => ContainsKey(key);
        public new object? this[object key]
        {
            get => TryGetValue(key, out var value) ? value : null;
            set => base[key] = value is string text ? Ended(text) : value;
        }
        // Avalonia puts the period that ends a right-to-left text on the right of a name, a number or a place that is filled in.
        // A mark in front of it that nobody sees (U+200F) brings it to the left, where WPF has it. In front, so that a menu can still cut off the dots.
        private static string Ended(string text)
        {
            int end = text.Length;
            while (end > 0 && text[end - 1] is '.' or '\u2026' or ':' or ';' or ',' or '!' or '?' or '"' or '\'' or '\u201D' or '\u2019' or '\u00BB') end--;
            int last = end - 1;
            while (last >= 0 && text[last] != '}' && char.IsPunctuation(text[last])) last--;
            if (last < 0 || end == text.Length || !char.IsAsciiLetterOrDigit(text[last]) && text[last] is not ('}' or '\u200E')) return text;
            foreach (char c in text)
                if (c is >= '\u0590' and <= '\u08FF' or >= '\uFB1D' and <= '\uFDFF' or >= '\uFE70' and <= '\uFEFC') return text.Insert(end, "\u200F");
            return text;
        }
    }
}
namespace System.ComponentModel
{
    public readonly record struct SortDescription(string PropertyName, ListSortDirection Direction);

    /// <summary>WPF's change watcher, over Avalonia's PropertyChanged.</summary>
    public sealed class DependencyPropertyDescriptor(AvaloniaProperty property)
    {
        private readonly Dictionary<(AvaloniaObject, EventHandler), EventHandler<AvaloniaPropertyChangedEventArgs>> _watchers = [];
        public static DependencyPropertyDescriptor FromProperty(AvaloniaProperty property, Type _) => new(property);
        public void AddValueChanged(AvaloniaObject target, EventHandler handler)
        {
            void Changed(object? sender, AvaloniaPropertyChangedEventArgs e) { if (e.Property == property) handler(sender, EventArgs.Empty); }
            _watchers[(target, handler)] = Changed;
            target.PropertyChanged += Changed;
        }
        public void RemoveValueChanged(AvaloniaObject target, EventHandler handler)
        {
            if (_watchers.Remove((target, handler), out var watcher)) target.PropertyChanged -= watcher;
        }
    }
}
namespace System.Windows.Controls { }
namespace System.Windows.Interop { /// <summary>No window has one here, so "is not HwndSource" takes the portable path.</summary>
    public sealed class HwndSource() : KillerFamily.Compat.PresentationSource(null!, null!) { public IntPtr Handle => IntPtr.Zero; }
    /// <summary>The window's own handle from the platform: the X window id on X11, zero where there is none yet.</summary>
    public sealed class WindowInteropHelper(Avalonia.Controls.Window window)
    {
        public IntPtr Handle => window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        public IntPtr EnsureHandle() => Handle;
    } }
namespace System.Windows.Controls.Primitives {
    /// <summary>WPF lines a dropped or side menu up with its target's near edge; Avalonia's plain Bottom and Right center it.</summary>
    public static class PlacementMode
    {
        public const Avalonia.Controls.PlacementMode Bottom = Avalonia.Controls.PlacementMode.BottomEdgeAlignedLeft, Right = Avalonia.Controls.PlacementMode.RightEdgeAlignedTop,
            Left = Avalonia.Controls.PlacementMode.LeftEdgeAlignedTop, Top = Avalonia.Controls.PlacementMode.TopEdgeAlignedLeft, MousePoint = Avalonia.Controls.PlacementMode.Pointer,
            Custom = Avalonia.Controls.PlacementMode.Custom,
            Relative = Avalonia.Controls.PlacementMode.AnchorAndGravity, RelativePoint = Avalonia.Controls.PlacementMode.AnchorAndGravity;
    }
    public class UniformGrid : Avalonia.Controls.Primitives.UniformGrid { } }
namespace System.IO
{
    /// <summary>WPF's decoders throw this for a broken image. Avalonia's never do, so the shared catch clauses that name it simply never match it here.</summary>
    public sealed class FileFormatException(string? message = null) : FormatException(message);
}
namespace System.Windows.Data
{
    /// <summary>The code-side bindings the shared files make: a property following the same one of another element.</summary>
    public sealed class Binding
    {
        public Binding() { }
        public Binding(string path) => Path = new(path);
        public static readonly object DoNothing = Avalonia.Data.BindingOperations.DoNothing;
        public PropertyPath Path { get; set; } = new("");
        public object? Source { get; set; }
        public BindingMode Mode { get; set; }
        public RelativeSource? RelativeSource { get; set; }
        public IValueConverter? Converter { get; set; }
        public object? ConverterParameter { get; set; }
    }
    /// <summary>One value made from several bindings, read one way.</summary>
    public sealed class MultiBinding
    {
        public List<Binding> Bindings { get; } = [];
        public KillerFamily.Compat.IMultiValueConverter? Converter { get; set; }
        public object? ConverterParameter { get; set; }
    }
    public enum RelativeSourceMode { Self, FindAncestor }
    /// <summary>The element a binding reads: the one it is set on, or the nearest one of a type above it.</summary>
    public sealed class RelativeSource(RelativeSourceMode mode, Type? ancestor = null, int level = 1)
    {
        public static RelativeSource Self { get; } = new(RelativeSourceMode.Self);
        public RelativeSourceMode Mode => mode;
        public Type? AncestorType => ancestor;
        public int AncestorLevel => level;
    }
}
namespace System.Windows
{
    /// <summary>What a binding reads, by name or as the property itself.</summary>
    public sealed class PropertyPath
    {
        public PropertyPath(string path) => Path = path;
        public PropertyPath(AvaloniaProperty property) => (Path, Property) = (property.Name, property);
        public string Path { get; }
        internal AvaloniaProperty? Property { get; }
    }
}
namespace System.Windows.Input
{

    public enum MouseButton { Left, Middle, Right, XButton1, XButton2 }
    public enum MouseButtonState { Released, Pressed }
    public class MouseEventArgs(PointerEventArgs e)
    {
        protected internal PointerEventArgs Inner { get; } = KillerFamily.Compat.PointerCapture.Remember(e);
        public bool Handled { get => e.Handled; set => e.Handled = value; }
        public object? OriginalSource => e.Source;
        public Point GetPosition(Visual? relativeTo) => e.GetPosition(relativeTo);
        /// <summary>One event reaching two handlers comes in two of these, and both lead back to the same event.</summary>
        public static implicit operator RoutedEventArgs(MouseEventArgs e) => e.Inner;
        public MouseButtonState LeftButton => e.GetCurrentPoint(null).Properties.IsLeftButtonPressed ? MouseButtonState.Pressed : MouseButtonState.Released;
    }
    public sealed class MouseButtonEventArgs(PointerEventArgs e, MouseButton button, int clicks) : MouseEventArgs(e)
    {
        internal PointerPressedEventArgs? Pressed => Inner as PointerPressedEventArgs;
        public MouseButton ChangedButton => button;
        public int ClickCount => clicks;
        public MouseButtonState ButtonState => Inner is PointerPressedEventArgs ? MouseButtonState.Pressed : MouseButtonState.Released;
    }
    public sealed class MouseWheelEventArgs(PointerWheelEventArgs e) : MouseEventArgs(e) { public int Delta => (int)(e.Delta.Y * 120); }
    /// <summary>Avalonia gives the modifiers with each event only, so the last key event's are kept.</summary>
    public static class Keyboard
    {
        public static KeyModifiers Modifiers { get; internal set; }
        /// <summary>Whether the last input was a key, kept by the window's own preview handlers.</summary>
        internal static bool UsedLast { get; set; }
        internal static readonly HashSet<Avalonia.Input.Key> Down = [];
        internal static bool Repeating { get; set; }
        internal static TopLevel? Root { get; set; }
        public static Avalonia.Input.IInputElement? FocusedElement => Root?.FocusManager?.GetFocusedElement();
        /// <summary>Avalonia has no empty focus, so the window itself takes it, which holds nothing to type into.</summary>
        public static void ClearFocus() => Root?.Focus();
        /// <summary>
        /// Caps, Num and Scroll Lock, read from the keyboard's lights, which Linux shows every user under
        /// /sys/class/leds. Any keyboard with the light on counts. No light to read (a system without one,
        /// or another key) answers false, which is what the warnings that ask take as nothing to say.
        /// </summary>
        public static bool IsKeyToggled(Avalonia.Input.Key key)
        {
            string? light = key switch
            {
                Avalonia.Input.Key.CapsLock => "capslock",
                Avalonia.Input.Key.NumLock => "numlock",
                Avalonia.Input.Key.Scroll => "scrolllock",
                _ => null,
            };
            if (light == null) return false;
            try
            {
                foreach (string led in Directory.EnumerateDirectories("/sys/class/leds", "*::" + light))
                    if (File.ReadAllText(Path.Combine(led, "brightness")).Trim() is { Length: > 0 } level && level != "0") return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            return false;
        }
    }
    public enum MouseDevice { Primary }
    public enum CaptureMode { None, Element, SubTree }
    /// <summary>An open menu sees the clicks outside it by itself here, so holding the mouse for one has nothing to do.</summary>
    public static class Mouse
    {
        public static MouseDevice PrimaryDevice => MouseDevice.Primary;
        public static MouseButtonState LeftButton => KillerFamily.Compat.PointerCapture.Last is { } last && last.GetCurrentPoint(null).Properties.IsLeftButtonPressed ? MouseButtonState.Pressed : MouseButtonState.Released;
        public static MouseButtonState RightButton => KillerFamily.Compat.PointerCapture.Last is { } last && last.GetCurrentPoint(null).Properties.IsRightButtonPressed ? MouseButtonState.Pressed : MouseButtonState.Released;
        public static object? DirectlyOver => KillerFamily.Compat.PointerCapture.Last?.Source;
        public static object? Captured => KillerFamily.Compat.PointerCapture.Last?.Pointer.Captured;
        public static bool Capture(Avalonia.Controls.Control? e, CaptureMode mode) { if (e is KillerFamily.Compat.ContextMenu card) card.Held = true; return true; }
        public static Point GetPosition(Visual relativeTo) => KillerFamily.Compat.PointerCapture.Last is { } last ? last.GetPosition(relativeTo) : new(-1, -1);
        public static Cursor? OverrideCursor { get; set { field = value; KillerFamily.Compat.CursorOverride.Set(value); } }
    }
    public sealed class KeyboardDevice { public KeyModifiers Modifiers { get; private init; } internal static KeyboardDevice With(KeyModifiers keys) => new() { Modifiers = keys }; }
    public sealed class InputManager
    {
        public static InputManager Current { get; } = new();
        private static readonly KeyboardDevice Keys = new();
        public object MostRecentInputDevice => Keyboard.UsedLast ? Keys : MouseDevice.Primary;
    }
    public enum FocusNavigationDirection { First, Next, Previous }
    public sealed record TraversalRequest(FocusNavigationDirection Direction);
    public static class ModifierKeys
    {
        public const KeyModifiers None = KeyModifiers.None, Control = KeyModifiers.Control, Alt = KeyModifiers.Alt, Shift = KeyModifiers.Shift, Windows = KeyModifiers.Meta;
    }
    public static class Key { public const Avalonia.Input.Key Delete = Avalonia.Input.Key.Delete, F2 = Avalonia.Input.Key.F2, Escape = Avalonia.Input.Key.Escape; }
}
namespace System.Windows.Media
{
    public static class Brushes { public static IBrush Black => Avalonia.Media.Brushes.Black; }
    public sealed class Typeface(FontFamily family, FontStyle style, FontWeight weight, FontStretch stretch)
    {
        public Typeface(string family) : this(new FontFamily(family), FontStyle.Normal, FontWeight.Normal, FontStretch.Normal) { }
        public static implicit operator Avalonia.Media.Typeface(Typeface t) => t._value;
        public bool TryGetGlyphTypeface(out GlyphTypeface face) { bool found = FontManager.Current.TryGetGlyphTypeface(_value, out var got) && got.FamilyName == _value.FontFamily.Name; face = got!; return found; }
        private readonly Avalonia.Media.Typeface _value = new(family, style, weight, stretch);
        public FontFamily FontFamily => _value.FontFamily;
        public FontWeight Weight => _value.Weight;
    }
    public class FormattedText(string text, Globalization.CultureInfo culture, Avalonia.Media.FlowDirection flow, Typeface face, double size, IBrush brush, double pixelsPerDip)
        : Avalonia.Media.FormattedText(text, culture, flow, face, size, brush)
    {
        public FormattedText(string text, Globalization.CultureInfo culture, Avalonia.Media.FlowDirection flow, Typeface face, double size, IBrush brush, object? substitution, KillerFamily.Compat.TextFormattingMode mode, double pixelsPerDip) : this(text, culture, flow, face, size, brush, pixelsPerDip) { }
        public double PixelsPerDip => pixelsPerDip;
        /// <summary>Avalonia gives null for empty text. WPF gives an empty outline.</summary>
        public new Avalonia.Media.Geometry BuildGeometry(Point origin) => base.BuildGeometry(origin) ?? new Avalonia.Media.StreamGeometry();
    }
    public static class VisualTreeHelper
    {
        public static int GetChildrenCount(AvaloniaObject parent) => parent is Visual v ? v.GetVisualChildren().Count() : 0;
        public static AvaloniaObject GetChild(AvaloniaObject parent, int index) => ((Visual)parent).GetVisualChildren().ElementAt(index);
        /// <summary>A window is the top, as in WPF. Avalonia keeps a host above it whose logical parent is the window
        /// again, so a walk that asks for either parent would never end.</summary>
        public static AvaloniaObject? GetParent(AvaloniaObject child) => child is TopLevel ? null : (child as Visual)?.GetVisualParent();
        public static Vector GetOffset(Visual visual) => new(visual.Bounds.X, visual.Bounds.Y);
        public static DpiScale GetDpi(Visual visual) => new(TopLevel.GetTopLevel(visual)?.RenderScaling ?? 1);
    }
}
namespace System.Windows.Media.Effects { }
namespace System.Windows.Media.Imaging { }
namespace System.Windows.Threading
{
    public class DispatcherTimer : Avalonia.Threading.DispatcherTimer
    {
        public DispatcherTimer() { }
        public DispatcherTimer(Avalonia.Threading.DispatcherPriority priority) : base(priority) { }
        public DispatcherTimer(Avalonia.Threading.DispatcherPriority priority, Avalonia.Threading.Dispatcher dispatcher) : base(priority, dispatcher) { }
        public DispatcherTimer(TimeSpan every, Avalonia.Threading.DispatcherPriority priority, EventHandler tick) : base(every, priority, tick) { }
        public DispatcherTimer(TimeSpan every, Avalonia.Threading.DispatcherPriority priority, EventHandler tick, Avalonia.Threading.Dispatcher dispatcher) : base(priority, dispatcher) { Interval = every; Tick += tick; Start(); }
    }
    public static class DispatcherPriority
    {
        public static Avalonia.Threading.DispatcherPriority Background => Avalonia.Threading.DispatcherPriority.Background;
        public static Avalonia.Threading.DispatcherPriority Loaded => Avalonia.Threading.DispatcherPriority.Loaded;
        public static Avalonia.Threading.DispatcherPriority Normal => Avalonia.Threading.DispatcherPriority.Normal;
        public static Avalonia.Threading.DispatcherPriority Render => Avalonia.Threading.DispatcherPriority.Render;
        public static Avalonia.Threading.DispatcherPriority ApplicationIdle => Avalonia.Threading.DispatcherPriority.ApplicationIdle;
        public static Avalonia.Threading.DispatcherPriority ContextIdle => Avalonia.Threading.DispatcherPriority.ContextIdle;
        public static Avalonia.Threading.DispatcherPriority Input => Avalonia.Threading.DispatcherPriority.Input;
        public static Avalonia.Threading.DispatcherPriority Send => Avalonia.Threading.DispatcherPriority.Send;
    }
}
namespace System.Windows.Documents { public class Run : Avalonia.Controls.Documents.Run; }

namespace System.Windows.Navigation { }

namespace System.Windows.Automation
{
    public static class AutomationProperties
    {
        public static readonly AvaloniaProperty NameProperty = Avalonia.Automation.AutomationProperties.NameProperty;
        public static readonly AvaloniaProperty ItemStatusProperty = Avalonia.Automation.AutomationProperties.ItemStatusProperty;
        public static void SetAutomationId(StyledElement e, string id) => Avalonia.Automation.AutomationProperties.SetAutomationId(e, id);
        public static void SetHelpText(StyledElement e, string? text) => Avalonia.Automation.AutomationProperties.SetHelpText(e, text);
        public static void SetName(StyledElement e, string? name) => Avalonia.Automation.AutomationProperties.SetName(e, name);
        public static void SetLabeledBy(StyledElement e, Avalonia.Controls.Control label) => Avalonia.Automation.AutomationProperties.SetLabeledBy(e, label);
        public static string GetName(StyledElement e) => Avalonia.Automation.AutomationProperties.GetName(e) ?? "";
        public static void SetAcceleratorKey(StyledElement e, string? keys) => e.SetValue(Avalonia.Automation.AutomationProperties.AcceleratorKeyProperty, keys);   // null takes the key away again
        public static void SetLiveSetting(StyledElement e, AutomationLiveSetting how) => Avalonia.Automation.AutomationProperties.SetLiveSetting(e, (Avalonia.Automation.AutomationLiveSetting)(int)how);
    }
    public enum AutomationLiveSetting { Off, Polite, Assertive }
}
namespace System.Windows.Shell
{
    /// <summary>The frame of a window that draws its own. Here it is the resize edge; the rest is kept and read back only.</summary>
    public sealed class WindowChrome
    {
        public double CaptionHeight { get; set; }
        public Thickness ResizeBorderThickness { get; set; }
        public CornerRadius CornerRadius { get; set; }
        public Thickness GlassFrameThickness { get; set; }
        public bool UseAeroCaptionButtons { get; set; }
        public static WindowChrome? GetWindowChrome(Avalonia.Controls.Window window) => KillerFamily.Compat.ResizeEdge.Of(window);
        public static void SetWindowChrome(Avalonia.Controls.Window window, WindowChrome chrome) => KillerFamily.Compat.ResizeEdge.Set(window, chrome);
        public static void SetIsHitTestVisibleInChrome(StyledElement e, bool on) => KillerFamily.Compat.Wpf.SetInChrome(e, on);
    }
}
namespace System.Windows.Automation.Peers
{
    public enum AutomationEvents { LiveRegionChanged }
    public enum AutomationControlType
    {
        TabItem = (int)Avalonia.Automation.Peers.AutomationControlType.TabItem, Group = (int)Avalonia.Automation.Peers.AutomationControlType.Group, ListItem = (int)Avalonia.Automation.Peers.AutomationControlType.ListItem,
        Custom = (int)Avalonia.Automation.Peers.AutomationControlType.Custom, Document = (int)Avalonia.Automation.Peers.AutomationControlType.Document,
        Button = (int)Avalonia.Automation.Peers.AutomationControlType.Button, Text = (int)Avalonia.Automation.Peers.AutomationControlType.Text,
    }
    public abstract class AutomationPeer;
    public class MenuItemAutomationPeer(Avalonia.Controls.MenuItem owner) : AutomationPeer
    {
        protected Avalonia.Controls.MenuItem Owner => owner;
        internal AutomationControlType ControlType => GetAutomationControlTypeCore();
        internal string ClassName => GetClassNameCore();
        protected virtual AutomationControlType GetAutomationControlTypeCore() => default;
        protected virtual string GetClassNameCore() => "MenuItem";
        internal string AcceleratorKey => GetAcceleratorKeyCore();
        internal string HelpText => GetHelpTextCore();
        protected virtual string GetAcceleratorKeyCore() => Avalonia.Automation.AutomationProperties.GetAcceleratorKey(owner) ?? "";
        protected virtual string GetHelpTextCore() => Avalonia.Automation.AutomationProperties.GetHelpText(owner) ?? "";
    }
    /// <summary>Carries the event a shared file raises for a live region to the screen reader: Avalonia announces nothing by itself.</summary>
    public sealed class UIElementAutomationPeer
    {
        private readonly Avalonia.Controls.Control _owner;
        private UIElementAutomationPeer(Avalonia.Controls.Control owner) => _owner = owner;
        public static UIElementAutomationPeer FromElement(Avalonia.Controls.Control owner) => new(owner);
        public static UIElementAutomationPeer CreatePeerForElement(Avalonia.Controls.Control owner) => new(owner);
        public void RaiseAutomationEvent(AutomationEvents raised)
        {
            if (raised == AutomationEvents.LiveRegionChanged) KillerFamily.Accessibility.ScreenReader.Say(_owner);
        }
    }
}
namespace System.Windows.Media.Animation
{
    public abstract class AnimationTimeline
    {
        public event EventHandler? Completed;
        internal void Finish() => Completed?.Invoke(this, EventArgs.Empty);
        internal abstract double? Start { get; }
        internal abstract double End { get; }
        internal abstract TimeSpan Span { get; }
        internal virtual TimeSpan Delay => TimeSpan.Zero;
        internal abstract double Ease(double t);
        internal virtual void Started() { }
        /// <summary>Forever starts the run over each time it ends, as a spinner does; anything else runs once.</summary>
        public RepeatBehavior RepeatBehavior { get; set; }
        /// <summary>Each run goes there and back again.</summary>
        public bool AutoReverse { get; set; }
        /// <summary>Stop gives the property back its own value at the end; HoldEnd leaves it at the last one.</summary>
        public FillBehavior FillBehavior { get; set; }
    }
    public enum FillBehavior { HoldEnd, Stop }
    public readonly record struct RepeatBehavior(bool IsForever)
    {
        public static RepeatBehavior Forever => new(true);
    }
    public readonly record struct Duration(TimeSpan TimeSpan);
    public enum EasingMode { EaseIn, EaseOut, EaseInOut }
    public abstract class EasingFunctionBase { public EasingMode EasingMode { get; set; } = EasingMode.EaseOut; internal abstract double Ease(double t); }
    public sealed class PowerCurve(double power)
    {
        internal double Ease(EasingMode mode, double t) => mode switch { EasingMode.EaseIn => Math.Pow(t, power), EasingMode.EaseOut => 1 - Math.Pow(1 - t, power),
            _ => t < 0.5 ? Math.Pow(2 * t, power) / 2 : 1 - Math.Pow(2 - 2 * t, power) / 2 };
    }
    public sealed class QuadraticEase : EasingFunctionBase { internal override double Ease(double t) => new PowerCurve(2).Ease(EasingMode, t); }
    public sealed class CubicEase : EasingFunctionBase { internal override double Ease(double t) => new PowerCurve(3).Ease(EasingMode, t); }
    public sealed class SineEase : EasingFunctionBase
    {
        internal override double Ease(double t) => EasingMode switch { EasingMode.EaseIn => 1 - Math.Cos(t * Math.PI / 2), EasingMode.EaseOut => Math.Sin(t * Math.PI / 2), _ => (1 - Math.Cos(t * Math.PI)) / 2 };
    }
    public enum ClockState { Active, Filling, Stopped }
    public sealed record Clock(ClockState CurrentState);
    public sealed class DoubleAnimation(double to, TimeSpan length) : AnimationTimeline
    {
        public DoubleAnimation(double from, double to, TimeSpan length) : this(to, length) => From = from;
        public double? From { get; set; }
        public double To => to;
        public TimeSpan Length => length;
        public TimeSpan? BeginTime { get; set; }
        public EasingFunctionBase? EasingFunction { get; set; }
        public event EventHandler? CurrentStateInvalidated;
        public DoubleAnimation(double from, double to, Duration length) : this(from, to, length.TimeSpan) { }
        public DoubleAnimation(double to, Duration length) : this(to, length.TimeSpan) { }
        internal override double? Start => From;
        internal override double End => to;
        internal override TimeSpan Span => length;
        internal override TimeSpan Delay => BeginTime ?? TimeSpan.Zero;
        internal override double Ease(double t) => EasingFunction?.Ease(t) ?? t;
        internal override void Started() => CurrentStateInvalidated?.Invoke(new Clock(ClockState.Active), EventArgs.Empty);
    }
    public sealed class GridLengthAnimation : AnimationTimeline
    {
        public double From { get; set; }
        public double To { get; set; }
        public Duration Duration { get; set; }
        public EasingFunctionBase? EasingFunction { get; set; }
        internal override double? Start => From;
        internal override double End => To;
        internal override TimeSpan Span => Duration.TimeSpan;
        internal override double Ease(double t) => EasingFunction?.Ease(t) ?? t;
    }
}
