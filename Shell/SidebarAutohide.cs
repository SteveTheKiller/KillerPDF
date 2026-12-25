using System.Windows;
using System.Windows.Controls;

namespace KillerPDF.Shell
{
    // Autohide rail (Shell/RailAutohide.cs) in this window: with the setting on, a folded sidebar's rail leaves the
    // window, and comes back over the document when the mouse rests at that edge.
    public partial class MainWindow
    {
        private const string RailAutohideSetting = "SidebarRailAutohide";

        private RailAutohide? _railAutohide;
        // The rail's track is in the unscaled grid, so its size there is in screen pixels (SbPx).
        private RailAutohide Autohide => _railAutohide ??= new RailAutohide(MainContentGrid, ContentPane, () => SbPx(SidebarRailSize), SidebarOuterGrid);

        private static bool RailAutohides => App.GetSetting(RailAutohideSetting) == "1";
        private bool RailAway => _railAutohide?.Away == true;

        /// <summary>Takes a folded sidebar's rail off the document when the setting is on. shown: it stays out until the
        /// mouse has left it.</summary>
        private void HideRail(bool shown)
        {
            if (!_sidebarCollapsed || !RailAutohides || _fullScreen || _sidebarCol is null) return;
            _sidebarCol.MinWidth = 0;
            _sidebarCol.Width = new GridLength(0);
            SidebarSplitter.Visibility = Visibility.Collapsed;   // it opens a sidebar beside the document, and would widen the rail
            Autohide.Fold(_sidebarSide, shown);
            Viewer.SetRailShadowEdge(null);
            ViewerB.SetRailShadowEdge(null);
            ContentPane.Margin = DocPaneInsetMargin();
        }

        /// <summary>Puts the rail back beside the document.</summary>
        private void ShowRail()
        {
            if (!RailAway) return;
            Autohide.Release();
            _sidebarCol.Width = new GridLength(SbPx(SidebarRailSize));
            _sidebarCol.MinWidth = SbPx(SidebarRailSize);
            SidebarSplitter.Visibility = Visibility.Visible;
            Dock? railEdge = RailEdge();
            Viewer.SetRailShadowEdge(railEdge);
            ViewerB.SetRailShadowEdge(railEdge);
            ContentPane.Margin = DocPaneInsetMargin();
        }

        private Dock? RailEdge() => _sidebarSide switch
        {
            SidebarSide.Top => Dock.Top,
            SidebarSide.Bottom => Dock.Bottom,
            _ => null,
        };

        private void ToggleRailAutohide()
        {
            App.SetSetting(RailAutohideSetting, RailAutohides ? "0" : "1");
            if (RailAutohides) HideRail(shown: true);
            else ShowRail();
        }
    }
}
