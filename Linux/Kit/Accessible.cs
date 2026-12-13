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
        Avalonia.Controls.Control.FocusAdornerProperty.OverrideDefaultValue<TemplatedControl>(new FuncTemplate<Avalonia.Controls.Control>(Ring));
        // The same rule as on Windows: an icon button reads as its tooltip.
        Avalonia.Controls.Control.LoadedEvent.AddClassHandler<ContentControl>((control, _) => Name(control));
        Avalonia.Controls.ToolTip.TipProperty.Changed.AddClassHandler<ContentControl>((control, _) => Name(control));
    }

    internal static Style? FocusStyleFor(Avalonia.Controls.Control control) => null;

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
        if (!ours && Readable(now) || Readable(Text(control.Content))) return;
        // WithHint puts its shortcut behind a marker; the name is what comes before it.
        string tip = Text(Avalonia.Controls.ToolTip.GetTip(control)).Split(KillerFamily.Layout.ShortcutHints.HintMarker)[0].Trim();
        if (!Readable(tip)) return;
        Given.AddOrUpdate(control, tip);
        AutomationProperties.SetName(control, tip);
    }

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
