// Controls the viewer puts on a page that the toolkit needs its own version of.
namespace KillerPDF.Controls;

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
