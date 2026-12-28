using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;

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
        // The same rule as on Windows: an icon button reads as its tooltip.
        Avalonia.Controls.Control.LoadedEvent.AddClassHandler<ContentControl>((control, _) => Name(control));
        Avalonia.Controls.ToolTip.TipProperty.Changed.AddClassHandler<ContentControl>((control, _) => Name(control));
        ContentControl.ContentProperty.Changed.AddClassHandler<ContentControl>((control, _) => Name(control));
        // A screen reader keeps the first name it was given until it is told of another, and the toolkit does not tell it.
        AutomationProperties.NameProperty.Changed.AddClassHandler<Avalonia.Controls.Control>((control, change) =>
            Avalonia.Automation.Peers.ControlAutomationPeer.FromElement(control)?.RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, change.OldValue, change.NewValue));
        Avalonia.Controls.Control.LoadedEvent.AddClassHandler<Avalonia.Controls.RadioButton>((radio, _) => OneTabStop(radio));
        ScreenReader.FollowFocus();
    }

    /// <summary>The same rule as on Windows: a group of radio buttons in a window is one Tab stop, on the option that's picked,
    /// and the arrow keys go from one to the next without picking it. Cards and menus have keys of their own.</summary>
    private static void OneTabStop(Avalonia.Controls.RadioButton radio)
    {
        if (radio.GetVisualParent() is not Avalonia.Controls.Panel group || group.Children.Count < 2 || group.IsSet(Avalonia.Input.KeyboardNavigation.TabNavigationProperty)
            || TopLevel.GetTopLevel(radio) is not Avalonia.Controls.Window || radio.FindLogicalAncestorOfType<Avalonia.Controls.ContextMenu>() != null
            || !group.Children.All(child => child is Avalonia.Controls.RadioButton option && option.GroupName == radio.GroupName)) return;
        Avalonia.Input.KeyboardNavigation.SetTabNavigation(group, Avalonia.Input.KeyboardNavigationMode.Once);
        void Land() => Avalonia.Input.KeyboardNavigation.SetTabOnceActiveElement(group, group.Children.OfType<Avalonia.Controls.RadioButton>().FirstOrDefault(option => option.IsChecked == true));
        Land();
        group.AddHandler(ToggleButton.IsCheckedChangedEvent, (_, _) => Land());
        group.KeyDown += OnGroupKey;
    }

    private static void OnGroupKey(object? sender, Avalonia.Input.KeyEventArgs e)
    {
        if (e.Handled || e.KeyModifiers != Avalonia.Input.KeyModifiers.None || sender is not Avalonia.Controls.Panel group || e.Source is not Avalonia.Controls.RadioButton at) return;
        int right = group.FlowDirection == Avalonia.Media.FlowDirection.RightToLeft ? -1 : 1;
        int step = e.Key switch
        {
            Avalonia.Input.Key.Down => 1,
            Avalonia.Input.Key.Up => -1,
            Avalonia.Input.Key.Right => right,
            Avalonia.Input.Key.Left => -right,
            _ => 0,
        };
        if (step == 0) return;
        e.Handled = true;
        var options = group.Children.OfType<Avalonia.Controls.RadioButton>().Where(option => option.IsEffectivelyEnabled && option.IsVisible).ToList();
        int from = options.IndexOf(at);
        if (from >= 0) options[(from + step + options.Count) % options.Count].Focus(Avalonia.Input.NavigationMethod.Directional);
    }

    // Every control has the family ring here, so this only has to differ from null, which means none (Wpf.NoRing).
    private static readonly Style FamilyRing = new Avalonia.Styling.Style();
    internal static Style? FocusStyleFor(Avalonia.Controls.Control control) => FamilyRing;

    /// <summary>For a pane that an app draws itself: no frame except in high contrast.</summary>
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
        control is ScrollViewer or Avalonia.Controls.UserControl or TreeView or TabControl or ILogicalScrollable ||
        control is SelectingItemsControl and not (Avalonia.Controls.ComboBox or Avalonia.Controls.MenuItem) ||
        control.GetType() == typeof(ItemsControl) || Is(control, "DataGrid");

    // Not every app has the package with the table in it, so its parts go by name.
    private static bool AlwaysRinged(Avalonia.Controls.Control control) =>
        control is Avalonia.Controls.Button or ListBoxItem or TreeViewItem or TabItem or Avalonia.Controls.MenuItem or Avalonia.Controls.ComboBox or RangeBase ||
        Is(control, "DataGridRow") || Is(control, "DataGridCell");

    private static bool Is(object control, string name)
    {
        for (var type = control.GetType(); type != null; type = type.BaseType) if (type.Name == name) return true;
        return false;
    }

    private static void Name(ContentControl control)
    {
        if (control is not (Avalonia.Controls.Button or ListBoxItem or TabItem)) return;
        string? now = AutomationProperties.GetName(control);
        bool ours = Given.TryGetValue(control, out var given) && Text(given.Words) == now;
        if (!ours && Readable(now)) return;
        object? content = control is HeaderedContentControl tab ? tab.Header : control.Content;
        // The toolkit takes the first text for the name. With a picture beside the caption that is the picture, a character of the
        // icon font, and for a tab it is the text of its page.
        if (content is Avalonia.Controls.Control shown && shown.GetSelfAndLogicalDescendants().OfType<TextBlock>().FirstOrDefault(block => Readable(Text(block))) is { } caption)
        {
            if (ours && given?.Words == caption) return;
            given?.Follows?.Dispose();
            Given.AddOrUpdate(control, new(caption, control.Bind(AutomationProperties.NameProperty, caption.GetObservable(TextBlock.TextProperty, _ => Text(caption)))));
            return;
        }
        given?.Follows?.Dispose();
        if (Readable(Text(content)))
        {
            // The tooltip can be set before the caption. A button with a caption reads as its caption.
            if (ours && Given.Remove(control)) control.ClearValue(AutomationProperties.NameProperty);
            return;
        }
        // WithHint puts its shortcut behind a marker; the name is what comes before it.
        string tip = Tip(control).Split(KillerFamily.Layout.ShortcutHints.HintMarker)[0].Trim();
        if (!Readable(tip)) return;
        Given.AddOrUpdate(control, new(tip, null));
        AutomationProperties.SetName(control, tip);
    }

    private static string Tip(ContentControl control)
    {
        object? tip = Avalonia.Controls.ToolTip.GetTip(control);
        if (tip is not (TextBlock or Avalonia.Controls.Panel) || tip is not Avalonia.Controls.Control { Parent: null } words) return Text(tip);
        // A text, or a panel with the words above their shortcut, has no parent until its tooltip opens, and without one its
        // localized words are empty, so the button read as its shortcut alone. The control stands in as the parent while the
        // text is read.
        control.ResourcesChanged -= Reread;
        control.ResourcesChanged += Reread;
        ((ISetLogicalParent)words).SetParent(control);
        try { return Text(words); }
        finally { ((ISetLogicalParent)words).SetParent(null); }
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
