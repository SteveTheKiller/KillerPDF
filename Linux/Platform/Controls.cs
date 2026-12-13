// Buttons, fields and option bars the viewer builds in code. Windows makes these from WPF control templates with triggers;
// here they are the toolkit's own controls in the theme's brushes.
using KillerPDF.Services;

namespace KillerPDF.Controls;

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
