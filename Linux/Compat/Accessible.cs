// Kit/Accessible.cs, for the toolkit's own content control: the bare name is this app's, which no button derives from.
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using AnyContent = Avalonia.Controls.ContentControl;

namespace KillerFamily.Accessibility;

/// <summary>The Linux half of AccessibleControls: the family focus ring for every control, and names for the icon-only ones.</summary>
internal static class AccessibleControls
{
    // The names this gave: the words of a tip, or the caption the name follows until it's let go.
    private sealed record Gave(object Words, IDisposable? Follows);
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Avalonia.Controls.Control, Gave> Given = new();
    private static bool _initialized;

    internal static void Initialize()
    {
        if (_initialized) return;
        _initialized = true;
        Avalonia.Controls.Control.FocusAdornerProperty.OverrideDefaultValue<TemplatedControl>(RingTemplate);
        // A control that sets no FocusAdorner of its own takes its adorner layer's default, not the property's
        // default value, so the family ring replaces the theme's default there. A control that sets its own keeps it.
        // The layer is made on the first keyboard focus, and the theme fills in its default as it arrives, so the
        // ring goes in at that moment, before the focused control asks for it.
        AdornerLayer.DefaultFocusAdornerProperty.Changed.AddClassHandler<AdornerLayer>((layer, _) =>
        {
            if (!ReferenceEquals(layer.DefaultFocusAdorner, RingTemplate)) layer.DefaultFocusAdorner = RingTemplate;
        });
        // The same rule as on Windows: a control with no words of its own reads as its tooltip.
        Avalonia.Controls.Control.LoadedEvent.AddClassHandler<TemplatedControl>((control, _) => Name(control));
        Avalonia.Controls.ToolTip.TipProperty.Changed.AddClassHandler<TemplatedControl>((control, _) => Name(control));
        AnyContent.ContentProperty.Changed.AddClassHandler<AnyContent>((control, _) => Name(control));   // the tip can be there before the caption
        // A screen reader keeps the first name it was given until it is told of another, and the toolkit does not tell it.
        AutomationProperties.NameProperty.Changed.AddClassHandler<Avalonia.Controls.Control>((control, change) =>
            Avalonia.Automation.Peers.ControlAutomationPeer.FromElement(control)?.RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, change.OldValue, change.NewValue));
    }

    /// <summary>For a pane that this app draws itself: no frame except in high contrast.</summary>
    internal static Style? PaneFocusStyle => null;

    private static readonly FuncTemplate<Avalonia.Controls.Control> RingTemplate = new(Ring);

    private static Avalonia.Controls.Control Ring()
    {
        var ring = new FocusRing();
        ring.AttachedToVisualTree += (_, _) =>
        {
            AdornerLayer.SetIsClipEnabled(ring, false);
            var around = AdornerLayer.GetAdornedElement(ring) as Avalonia.Controls.Control;
            // The same rule as on Windows: a pane has no frame around it, whatever key put the keyboard there.
            ring.IsVisible = around == null || System.Windows.SystemParameters.HighContrast || !IsPane(around) && (AlwaysRinged(around) || !KillerFamily.Compat.Wpf.GetNoRing(around));
            if (around != null && KillerFamily.Compat.Wpf.GetRing(around) is { } own) { ring.Inset = 0; ring.Margin = own; return; }
            // An icon-sized control has no room inside, so its ring goes just outside it.
            var size = around?.Bounds.Size ?? default;
            ring.Inset = size.Width is > 0 and < 21 || size.Height is > 0 and < 21 ? -3 : 2;
            ring.Margin = new Avalonia.Thickness(ring.Inset);
        };
        return ring;
    }

    private static bool IsPane(Avalonia.Controls.Control control) =>
        control is Avalonia.Controls.ScrollViewer or Avalonia.Controls.UserControl or Avalonia.Controls.TreeView or Avalonia.Controls.TabControl or ILogicalScrollable ||
        control is SelectingItemsControl and not (Avalonia.Controls.ComboBox or Avalonia.Controls.MenuItem) ||
        control.GetType() == typeof(Avalonia.Controls.ItemsControl);

    private static bool AlwaysRinged(Avalonia.Controls.Control control) =>
        control is Avalonia.Controls.Button or Avalonia.Controls.ListBoxItem or Avalonia.Controls.TreeViewItem or Avalonia.Controls.TabItem
            or Avalonia.Controls.MenuItem or Avalonia.Controls.ComboBox or RangeBase;

    private static void Name(TemplatedControl control)
    {
        if (control is not (Avalonia.Controls.Button or Avalonia.Controls.ListBoxItem or Avalonia.Controls.TabItem or Avalonia.Controls.TextBox
            or Avalonia.Controls.ComboBox or RangeBase)) return;
        string? now = AutomationProperties.GetName(control);
        bool ours = Given.TryGetValue(control, out var given) && Text(given.Words) == now;
        if (!ours && Readable(now)) return;
        object? content = control is HeaderedContentControl headed ? headed.Header : (control as AnyContent)?.Content;
        // The toolkit takes the first text in the content for the name. With a picture beside the caption that is the picture, a
        // character of the icon font.
        if (content is Avalonia.Controls.Control and not Avalonia.Controls.TextBlock && Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants((Avalonia.LogicalTree.ILogical)content)
                .OfType<Avalonia.Controls.TextBlock>().FirstOrDefault(block => Readable(Text(block))) is { } caption)
        {
            if (ours && given?.Words == caption) return;
            given?.Follows?.Dispose();
            Given.AddOrUpdate(control, new(caption, control.Bind(AutomationProperties.NameProperty, caption.GetObservable(Avalonia.Controls.TextBlock.TextProperty, _ => Text(caption)))));
            return;
        }
        given?.Follows?.Dispose();
        // WithHint puts its shortcut behind a marker; the name is what comes before it.
        string tip = Tip(control).Split(KillerFamily.Layout.ShortcutHints.HintMarker)[0].Trim();
        if (Readable(Text(content)) || !Readable(tip))
        {
            // A name this gave from a tip that has since gone, or that the control's own words now replace, is taken back.
            if (ours) { Given.Remove(control); control.ClearValue(AutomationProperties.NameProperty); }
            return;
        }
        Given.AddOrUpdate(control, new(tip, null));
        AutomationProperties.SetName(control, tip);
    }

    private static string Tip(TemplatedControl control)
    {
        object? tip = Avalonia.Controls.ToolTip.GetTip(control);
        if (tip is not Avalonia.Controls.Control { Parent: null } words) return Text(tip);
        // A tip has no parent until it opens, and without one its words from the language file are empty, so the button read
        // as its shortcut alone. The control stands in as the parent while the text is read.
        control.ResourcesChanged -= Reread;
        control.ResourcesChanged += Reread;
        ((Avalonia.Controls.ISetLogicalParent)words).SetParent(control);
        try { return Text(words); }
        finally { ((Avalonia.Controls.ISetLogicalParent)words).SetParent(null); }
    }

    private static void Reread(object? sender, Avalonia.Controls.ResourcesChangedEventArgs e) => Name((TemplatedControl)sender!);

    private static string Text(object? value) => value switch
    {
        string text => text.Trim(),
        Avalonia.Controls.TextBlock { Inlines.Count: > 0 } block => string.Concat(block.Inlines!.OfType<Avalonia.Controls.Documents.Run>().Select(run => run.Text)).Trim(),
        Avalonia.Controls.TextBlock block => block.Text?.Trim() ?? "",
        AnyContent content => Text(content.Content),
        Avalonia.Controls.Panel panel => panel.Children.Select(Text).FirstOrDefault(Readable) ?? "",
        _ => "",
    };

    private static bool Readable(string? text) => text?.Any(c => char.IsLetterOrDigit(c) && char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.PrivateUse) == true;
}
