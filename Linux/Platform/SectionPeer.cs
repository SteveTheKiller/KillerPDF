// What a screen reader is told about a section header: its name, and whether the section is open.
global using ExpandCollapseState = Avalonia.Automation.ExpandCollapseState;
using Avalonia.Automation;
using Avalonia.Automation.Provider;

namespace KillerPDF.Controls;

internal sealed class SectionPeer(SectionHeader owner) : Avalonia.Automation.Peers.ToggleButtonAutomationPeer(owner), IExpandCollapseProvider
{
    public ExpandCollapseState ExpandCollapseState => owner.IsChecked == true ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;
    public bool ShowsMenu => false;
    public void Announce(ExpandCollapseState before, ExpandCollapseState now) =>
        RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, before, now);
    public void Expand() => owner.IsChecked = true;
    public void Collapse() => owner.IsChecked = false;
}
