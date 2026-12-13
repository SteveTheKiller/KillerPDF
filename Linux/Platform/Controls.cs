// Buttons, fields and option bars the viewer builds in code. Windows makes these from WPF control templates with triggers;
// here they are the toolkit's own controls in the theme's brushes.
using KillerPDF.Services;

namespace KillerPDF.Controls;

internal static class UiKit
{
    private static T Res<T>(string key, T fallback) => Avalonia.Application.Current?.TryFindResource(key) is T found ? found : fallback;
    public static FontFamily UiFont => Res("UiFont", FontFamily.Default);
    public static FontFamily IconFont => Res("IconFont", FontFamily.Default);
    public static CornerRadius RadCard => Res("RadCard", new CornerRadius(6));
    public const double InlineFlyoutRestOpacity = 0.96;

    public static Button Make(object content, bool accent)
    {
        var button = new Button { Content = content, FontFamily = UiFont, FontSize = 11, Padding = new(12, 3), MinWidth = 60, BorderThickness = new(1),
            CornerRadius = Res("RadControl", new CornerRadius(4)), HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
        button.SetResourceReference(TemplatedControl.BackgroundProperty, accent ? "PrimaryBrush" : "TextFieldBrush");
        button.SetResourceReference(TemplatedControl.ForegroundProperty, accent ? "OnPrimaryBrush" : "TextBrush");
        button.SetResourceReference(TemplatedControl.BorderBrushProperty, accent ? "PrimaryBrush" : "PaneBorderBrush");
        return button;
    }
    public static TextBox Field(double width = double.NaN)
    {
        var box = new TextBox { Width = width, FontFamily = UiFont, FontSize = 12 };
        box.SetResourceReference(TemplatedControl.BackgroundProperty, "TextFieldBrush");
        box.SetResourceReference(TemplatedControl.ForegroundProperty, "TextBrush");
        box.SetResourceReference(TemplatedControl.BorderBrushProperty, "PaneBorderBrush");
        return box;
    }
    public static StackPanel ButtonRow(params Button[] buttons)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 10, 0, 0), Spacing = 8 };
        row.Children.AddRange(buttons);
        return row;
    }
    public static Border InlineFlyout(Avalonia.Controls.Control content)
    {
        var card = new Border { Child = content, Padding = new(6), BorderThickness = new(1), CornerRadius = RadCard, Opacity = InlineFlyoutRestOpacity };
        card.SetResourceReference(Border.BackgroundProperty, "MenuBackgroundBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "PaneBorderBrush");
        return card;
    }
}

public static class ToolOptionsControls
{
    public const double ControlHeight = 24;
    public static Avalonia.Controls.Control Check(string label, bool isChecked, string name, Action<bool> changed, params object?[] _)
    {
        var box = new CheckBox { Content = label, IsChecked = isChecked, Height = ControlHeight };
        Avalonia.Automation.AutomationProperties.SetName(box, name);
        box.IsCheckedChanged += (_, _) => changed(box.IsChecked == true);
        return box;
    }
}

/// <summary>A tool's options in one row. Moving groups that do not fit into a menu is not ported yet; the row wraps.</summary>
public sealed class ToolOptionsBar : Border
{
    public const double RowHeight = 27;
    private readonly WrapPanel _row = new();
    private readonly Dictionary<string, Avalonia.Controls.Control> _groups = [];
    public EditTool Tool { get; }
    public ToggleButton OverflowButton { get; } = new();
    public ToolOptionsBar(EditTool tool, string name, string moreName)
    {
        Tool = tool; Child = _row; MinHeight = RowHeight; Padding = new(8, 1);
        this.SetResourceReference(BackgroundProperty, "BackgroundBrush");
        Avalonia.Automation.AutomationProperties.SetName(this, name);
    }
    public void Add(string id, Avalonia.Controls.Control content, Button? compact = null, bool overflowOnly = false) { _groups[id] = content; content.Margin = new(0, 0, 12, 0); _row.Children.Add(content); }
    public Avalonia.Controls.Control? GroupContent(string id) => _groups.GetValueOrDefault(id);
    public static void RemeasureOwner(AvaloniaObject? element) { }
    internal void Retire() { }
    internal static Popup MakePopup(Avalonia.Controls.Control? target, Avalonia.Controls.Control content, bool rightAligned) =>
        new() { PlacementTarget = target, Child = UiKit.InlineFlyout(content) };
}

/// <summary>The hit area over a PDF link on the page: clicked, or reached with Tab and followed with Enter.</summary>
internal sealed class LinkOverlay : Canvas
{
    private readonly Action _follow;
    internal LinkOverlay(Action follow) { _follow = follow; Focusable = true; IsTabStop = true; }
    internal void Follow() => _follow();
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key != Key.Enter) return;
        Follow(); e.Handled = true;
    }
    protected override Avalonia.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new Peer(this);
    private sealed class Peer(LinkOverlay owner) : Avalonia.Automation.Peers.ControlAutomationPeer(owner), Avalonia.Automation.Provider.IInvokeProvider
    {
        protected override Avalonia.Automation.Peers.AutomationControlType GetAutomationControlTypeCore() => Avalonia.Automation.Peers.AutomationControlType.Hyperlink;
        protected override string GetClassNameCore() => "PdfLink";
        protected override string? GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : Avalonia.Controls.ToolTip.GetTip(owner) as string;
        public void Invoke() => owner.Follow();
    }
}
