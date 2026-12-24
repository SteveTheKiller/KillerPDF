using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;

namespace KillerFamily.Accessibility;

/// <summary>The Linux half of AccessibleControls: the family focus ring for every control, and names for the icon-only ones.</summary>
internal static class AccessibleControls
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Avalonia.Controls.Control, string> Given = new();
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
        // The same rule as on Windows: an icon button reads as its tooltip.
        Avalonia.Controls.Control.LoadedEvent.AddClassHandler<ContentControl>((control, _) => Name(control));
        Avalonia.Controls.ToolTip.TipProperty.Changed.AddClassHandler<ContentControl>((control, _) => Name(control));
        ContentControl.ContentProperty.Changed.AddClassHandler<ContentControl>((control, _) => Name(control));
    }

    internal static Style? FocusStyleFor(Avalonia.Controls.Control control) => null;

    private static readonly FuncTemplate<Avalonia.Controls.Control> RingTemplate = new(Ring);

    private static Avalonia.Controls.Control Ring()
    {
        var ring = new FocusRing();
        ring.AttachedToVisualTree += (_, _) =>
        {
            // An icon-sized control has no room inside, so its ring goes just outside it.
            var size = AdornerLayer.GetAdornedElement(ring)?.Bounds.Size ?? default;
            ring.Inset = size.Width is > 0 and < 21 || size.Height is > 0 and < 21 ? -3 : 2;
            ring.Margin = new Avalonia.Thickness(ring.Inset);
            AdornerLayer.SetIsClipEnabled(ring, false);
        };
        return ring;
    }

    private static void Name(ContentControl control)
    {
        if (control is not (Avalonia.Controls.Button or ListBoxItem or TabItem)) return;
        string? now = AutomationProperties.GetName(control);
        bool ours = Given.TryGetValue(control, out string? given) && given == now;
        if (!ours && Readable(now)) return;
        if (Readable(Text(control.Content)))
        {
            // The tooltip can be set before the caption. A button with a caption reads as its caption.
            if (ours && Given.Remove(control)) control.ClearValue(AutomationProperties.NameProperty);
            return;
        }
        // WithHint puts its shortcut behind a marker; the name is what comes before it.
        string tip = Tip(control).Split(KillerFamily.Layout.ShortcutHints.HintMarker)[0].Trim();
        if (!Readable(tip)) return;
        Given.AddOrUpdate(control, tip);
        AutomationProperties.SetName(control, tip);
    }

    private static string Tip(ContentControl control)
    {
        object? tip = Avalonia.Controls.ToolTip.GetTip(control);
        if (tip is not TextBlock { Parent: null } block) return Text(tip);
        // A block has no parent until its tooltip opens, and without one its localized runs are empty, so the button read
        // as its shortcut alone. The control stands in as the parent while the text is read.
        control.ResourcesChanged -= Reread;
        control.ResourcesChanged += Reread;
        ((ISetLogicalParent)block).SetParent(control);
        try { return Text(block); }
        finally { ((ISetLogicalParent)block).SetParent(null); }
    }

    private static void Reread(object? sender, ResourcesChangedEventArgs e) => Name((ContentControl)sender!);

    private static string Text(object? value) => value switch
    {
        string text => text.Trim(),
        TextBlock { Inlines.Count: > 0 } block => string.Concat(block.Inlines!.OfType<Avalonia.Controls.Documents.Run>().Select(run => run.Text)).Trim(),
        TextBlock block => block.Text?.Trim() ?? "",
        ContentControl content => Text(content.Content),
        Avalonia.Controls.Panel panel => panel.Children.Select(Text).FirstOrDefault(Readable) ?? "",
        _ => "",
    };

    private static bool Readable(string? text) => text?.Any(c => char.IsLetterOrDigit(c) && char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.PrivateUse) == true;
}
