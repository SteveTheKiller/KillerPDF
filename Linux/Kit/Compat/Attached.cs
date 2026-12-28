using System.Windows;
namespace KillerFamily.Compat;

/// <summary>Attached properties the translated XAML leans on.</summary>
public sealed class Wpf : AvaloniaObject
{
    /// <summary>A Visibility resource driving IsVisible.</summary>
    public static readonly AttachedProperty<object?> VisibilityProperty = AvaloniaProperty.RegisterAttached<Wpf, Visual, object?>("Visibility");
    /// <summary>The value a set of DataTriggers compares: it becomes a style class, "Switch/AP" as v-SwitchAP.</summary>
    public static readonly AttachedProperty<object?> SwitchProperty = AvaloniaProperty.RegisterAttached<Wpf, StyledElement, object?>("Switch");
    /// <summary>A DataTrigger that tests for True.</summary>
    public static readonly AttachedProperty<object?> OnProperty = AvaloniaProperty.RegisterAttached<Wpf, StyledElement, object?>("On");
    /// <summary>What a DataTrigger tests for being empty: nothing, or an empty text, gives the style class "blank".</summary>
    public static readonly AttachedProperty<object?> BlankProperty = AvaloniaProperty.RegisterAttached<Wpf, StyledElement, object?>("Blank", defaultValue: "not looked at yet");
    public static void SetBlank(StyledElement e, object? v) => e.SetValue(BlankProperty, v);
    public static object? GetBlank(StyledElement e) => e.GetValue(BlankProperty);
    public static readonly AttachedProperty<bool> CompactProperty = AvaloniaProperty.RegisterAttached<Wpf, StyledElement, bool>("Compact");
    /// <summary>Title bar parts that take clicks; anywhere else on the bar drags the window.</summary>
    public static readonly AttachedProperty<bool> InChromeProperty = AvaloniaProperty.RegisterAttached<Wpf, StyledElement, bool>("InChrome");
    public static void SetInChrome(StyledElement e, bool v) => e.SetValue(InChromeProperty, v);
    public static bool GetInChrome(StyledElement e) => e.GetValue(InChromeProperty);
    public static void SetVisibility(Visual e, object? v) => e.SetValue(VisibilityProperty, v);
    public static object? GetVisibility(Visual e) => e.GetValue(VisibilityProperty);
    public static void SetSwitch(StyledElement e, object? v) => e.SetValue(SwitchProperty, v);
    public static object? GetSwitch(StyledElement e) => e.GetValue(SwitchProperty);
    public static void SetOn(StyledElement e, object? v) => e.SetValue(OnProperty, v);
    public static object? GetOn(StyledElement e) => e.GetValue(OnProperty);
    public static void SetCompact(StyledElement e, bool v) => e.SetValue(CompactProperty, v);
    public static bool GetCompact(StyledElement e) => e.GetValue(CompactProperty);

    /// <summary>Shown unless the theme's opacity is 0, so a flat theme runs no blur that draws nothing.</summary>
    public static readonly AttachedProperty<object?> OpaqueProperty = AvaloniaProperty.RegisterAttached<Wpf, Visual, object?>("Opaque");
    public static void SetOpaque(Visual e, object? v) => e.SetValue(OpaqueProperty, v);
    public static object? GetOpaque(Visual e) => e.GetValue(OpaqueProperty);

    /// <summary>How strongly a text box's selection is drawn, 0 to 1. Avalonia has no such value and draws the brush as it is.</summary>
    public static readonly AttachedProperty<double> SelectionOpacityProperty = AvaloniaProperty.RegisterAttached<Wpf, StyledElement, double>("SelectionOpacity", 1);
    public static void SetSelectionOpacity(StyledElement e, double v) => e.SetValue(SelectionOpacityProperty, v);
    public static double GetSelectionOpacity(StyledElement e) => e.GetValue(SelectionOpacityProperty);
    /// <summary>What a text box's template draws its selection with: the box's brush at that strength.</summary>
    public static readonly Avalonia.Data.Converters.IMultiValueConverter SelectionFill = new Avalonia.Data.Converters.FuncMultiValueConverter<object?, IBrush?>(from =>
        from.ToArray() is not [IBrush brush, double strength] ? null
            : strength < 1 && brush is ISolidColorBrush solid ? new Avalonia.Media.Immutable.ImmutableSolidColorBrush(solid.Color, solid.Opacity * strength) : brush);

    /// <summary>A border whose top or bottom corners go square, where an open list joins its box.</summary>
    public static readonly AttachedProperty<string?> SquareProperty = AvaloniaProperty.RegisterAttached<Wpf, Border, string?>("Square");
    public static void SetSquare(Border e, string? v) => e.SetValue(SquareProperty, v);
    public static string? GetSquare(Border e) => e.GetValue(SquareProperty);

    /// <summary>Where a control's focus ring goes, from the FocusRing in its FocusVisualStyle. Without one it goes by the control's size.</summary>
    public static readonly AttachedProperty<Thickness?> RingProperty = AvaloniaProperty.RegisterAttached<Wpf, Avalonia.Controls.Control, Thickness?>("Ring");
    public static void SetRing(Avalonia.Controls.Control e, Thickness? v) => e.SetValue(RingProperty, v);
    public static Thickness? GetRing(Avalonia.Controls.Control e) => e.GetValue(RingProperty);

    /// <summary>A control whose FocusVisualStyle is null, so it has no focus ring (Accessible.cs says which ones keep theirs).</summary>
    public static readonly AttachedProperty<bool> NoRingProperty = AvaloniaProperty.RegisterAttached<Wpf, Avalonia.Controls.Control, bool>("NoRing");
    public static void SetNoRing(Avalonia.Controls.Control e, bool v) => e.SetValue(NoRingProperty, v);
    public static bool GetNoRing(Avalonia.Controls.Control e) => e.GetValue(NoRingProperty);

    /// <summary>A named element's theme references, "Property=Key" joined by semicolons. They go through the follower, so
    /// a value the code sets later stays, as it does in WPF; a plain DynamicResource would write over it at the next move.</summary>
    public static readonly AttachedProperty<string?> FollowProperty = AvaloniaProperty.RegisterAttached<Wpf, StyledElement, string?>("Follow");
    public static void SetFollow(StyledElement e, string? v) => e.SetValue(FollowProperty, v);
    public static string? GetFollow(StyledElement e) => e.GetValue(FollowProperty);

    /// <summary>An element inside a data template whose WPF events the page handles. The page's generated HookEvents
    /// registers what to hook under this name, and each copy of the element is hooked once, as it first joins the page.</summary>
    public static readonly AttachedProperty<string?> HookProperty = AvaloniaProperty.RegisterAttached<Wpf, Visual, string?>("Hook");
    public static void SetHook(Visual e, string? v) => e.SetValue(HookProperty, v);
    public static string? GetHook(Visual e) => e.GetValue(HookProperty);
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Visual, Dictionary<string, Action<object>>> Hooks = new();
    public static void HookTemplate<T>(Visual page, string name, Action<T> hook) where T : class => Hooks.GetOrCreateValue(page)[name] = e => hook((T)e);

    private static readonly KillerPDF.Controls.GlyphContentConverter Glyph = new();
    static Wpf()
    {
        HookProperty.Changed.AddClassHandler<Visual>((e, c) =>
        {
            if (c.NewValue is not string name) return;
            void Joined(object? s, VisualTreeAttachmentEventArgs a)
            {
                for (var up = Avalonia.VisualTree.VisualExtensions.GetVisualParent(e); up != null; up = Avalonia.VisualTree.VisualExtensions.GetVisualParent(up))
                    if (Hooks.TryGetValue(up, out var named) && named.TryGetValue(name, out var hook)) { e.AttachedToVisualTree -= Joined; hook(e); return; }
            }
            e.AttachedToVisualTree += Joined;
        });
        FollowProperty.Changed.AddClassHandler<StyledElement>((e, c) =>
        {
            foreach (string pair in (c.NewValue as string ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                int cut = pair.IndexOf('=');
                var property = AvaloniaPropertyRegistry.Instance.FindRegistered(e, pair[..cut]) ?? throw new InvalidOperationException(e.GetType().Name + " has no " + pair);
                WpfExtensions.Follow(e, property, e.GetResourceObservable(pair[(cut + 1)..]));
            }
        });
        SquareProperty.Changed.AddClassHandler<Border>((e, c) =>
        {
            e.ClearValue(Border.CornerRadiusProperty);
            var r = e.CornerRadius;
            if (c.NewValue is "Top") e.CornerRadius = new(0, 0, r.BottomRight, r.BottomLeft);
            else if (c.NewValue is "Bottom") e.CornerRadius = new(r.TopLeft, r.TopRight, 0, 0);
        });
        OpaqueProperty.Changed.AddClassHandler<Visual>((e, c) => e.IsVisible = c.NewValue is not 0.0);
        VisibilityProperty.Changed.AddClassHandler<Visual>((e, c) =>
        {
            // The theme gives the value itself, a template its name.
            if (c.NewValue is Visibility v || c.NewValue is string name && Enum.TryParse(name, out v)) e.IsVisible = v == Visibility.Visible;
        });
        SwitchProperty.Changed.AddClassHandler<StyledElement>((e, c) =>
        {
            if (Class(c.OldValue) is { } old) e.Classes.Remove(old);
            if (Class(c.NewValue) is { } now) e.Classes.Add(now);
        });
        ContentControl.ContentProperty.Changed.AddClassHandler<Avalonia.Controls.Button>((e, c) =>
            e.Classes.Set("glyph", Glyph.Convert(c.NewValue!, typeof(bool), null!, System.Globalization.CultureInfo.InvariantCulture) is true));
        OnProperty.Changed.AddClassHandler<StyledElement>((e, c) => e.Classes.Set("t-on", c.NewValue is true));
        BlankProperty.Changed.AddClassHandler<StyledElement>((e, c) => e.Classes.Set("blank", c.NewValue is null or ""));
        // A style can't compare a Tag itself: it would turn the word into the Tag's type, and throw when that is a number.
        Avalonia.Controls.Control.TagProperty.Changed.AddClassHandler<Avalonia.Controls.Control>((e, c) =>
        {
            if (Word(c.OldValue) is { } old) e.Classes.Remove(old);
            if (Word(c.NewValue) is { } now) e.Classes.Add(now);
        });
        // WPF's list stays where it is when code selects a row. Avalonia's goes to the row, at a place worked out from
        // the average height, which leaves a gap above lists whose rows differ.
        Avalonia.Controls.Primitives.SelectingItemsControl.AutoScrollToSelectedItemProperty.OverrideDefaultValue<Avalonia.Controls.ListBox>(false);
        // A list hides a row to use it again for another item, and one hidden under the pointer keeps its hover look.
        Visual.IsVisibleProperty.Changed.AddClassHandler<Avalonia.Controls.ListBoxItem>((row, _) =>
        {
            if (row.IsVisible || !row.IsPointerOver) return;
            foreach (var part in Avalonia.VisualTree.VisualExtensions.GetSelfAndVisualDescendants(row).OfType<InputElement>()) PointerOver(part, false);
        });
    }
    [System.Runtime.CompilerServices.UnsafeAccessor(System.Runtime.CompilerServices.UnsafeAccessorKind.Method, Name = "set_IsPointerOver")]
    private static extern void PointerOver(InputElement element, bool over);
    private static string? Word(object? tag) => tag is string { Length: > 0 } word && word.All(char.IsAsciiLetterOrDigit) ? "tag-" + word : null;
    private static string? Class(object? value) => value switch { null => null, string { Length: 0 } => "v-empty", _ => "v-" + string.Concat(value.ToString()!.Where(char.IsAsciiLetterOrDigit)) };
}
