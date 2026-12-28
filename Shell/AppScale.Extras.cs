using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace KillerPDF.Shell
{
    /// <summary>
    /// APP-OWNED: KillerPDF's side of the kit app size (Shell/AppScale.cs). Only the chrome scales:
    /// the title bar, the toolbar row, the sidebar, the footer and both panes' tab strips. The
    /// document pane is deliberately untouched, so the app size and the page zoom stay two separate
    /// controls. The sidebar column keeps its logical width across a change (SbPx), and the
    /// readout is held against the fit pipeline's status.
    /// </summary>
    public partial class MainWindow
    {
        // The kit's text-mode switch targets ScaleHost. KillerPDF has no single scaled element, so
        // ScaleHost is the toolbar row; ApplyAppScaleTo below gives the sidebar and the tab strips
        // the same text mode and transform. The title bar and the footer grow the kit's way.
        private FrameworkElement ScaleHost => ToolbarRowBorder;

        /// <summary>The current app size, for dialogs that open at the window's scale.</summary>
        internal double AppScale => _appScale;

        // The sidebar column lives in the UNSCALED grid (screen px) while its content lays
        // out at screen/scale logical px. Every site that pushes a logical sidebar width
        // (SidebarMinOpen, SidebarMaxPages, the 24px collapse strip...) into the column
        // converts through this, so the sidebar's LOGICAL width holds steady across scales
        // and the thumbnails grow with the rest of the chrome instead of being squeezed.
        internal double SbPx(double logical) => logical * _appScale;

        private double _appScaleApplied = 1.0;

        /// <summary>The title bar and everything in it grow with the app size as one piece, the kit's way (TitleBarSize). Called
        /// when the app size, the theme or the display's scale changes.</summary>
        private void SizeTitleBar()
        {
            SizeFooter();   // at the same moments
            double tall = TryFindResource("TitleBarHeight") is double set && set > 0 ? set : 29;
            bool classic = Services.ThemeManager.Current == Services.Theme.SE98;
            double height = KillerFamily.Windowing.TitleBarSize.Grow(TitleBarParts, tall, _appScale, classic);
            // The buttons end where the bar does, also where whole pixels made it another height than the size alone. In 98SE
            // their size is TitleBarSize's.
            if (!classic && _appScale != 1) TitleBarParts.Resources["CaptionButtonHeight"] = height / _appScale;
            if (TitleBarBorder.Height == height) return;
            TitleBarBorder.Height = height;
            // Trash Polka pins its ink to the window: a taller bar moves the surfaces under it, so they repaint.
            if (IsLoaded) Dispatcher.BeginInvoke(new Action(Controls.ThemeMotif.Retune), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        /// <summary>The footer grows and shrinks with the app size as the title bar does. The border has the height, not its row: full
        /// screen takes the row away and puts it back.</summary>
        private void SizeFooter()
        {
            double tall = TryFindResource("FooterHeight") is double set && set > 0 ? set : 24;
            double height = KillerFamily.Windowing.TitleBarSize.Footer(tall, _appScale, FooterParts, FooterGrip);
            if (FooterBorder.Height == height) return;
            FooterBorder.Height = height;
            if (IsLoaded) Dispatcher.BeginInvoke(new Action(Controls.ThemeMotif.Retune), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        partial void ApplyAppScaleTo(double scale, ref bool handled)
        {
            handled = true;
            var t = scale == 1.0 ? Transform.Identity : new ScaleTransform(scale, scale);
            // BOTH panes: each carries its own strip, and scaling only the focused one would leave
            // the other pane's tabs at the previous size.
            foreach (FrameworkElement host in new FrameworkElement[]
                     { ToolbarRowBorder, SidebarOuterGrid,
                       Viewer.TabStripBorderCtl, ViewerB.TabStripBorderCtl })
            {
                host.LayoutTransform = t;
                if (scale == 1.0)
                {
                    host.ClearValue(TextOptions.TextFormattingModeProperty);
                    host.ClearValue(TextOptions.TextRenderingModeProperty);
                }
                else
                {
                    TextOptions.SetTextFormattingMode(host, TextFormattingMode.Ideal);
                    TextOptions.SetTextRenderingMode(host, TextRenderingMode.Grayscale);
                }
            }
            SizeTitleBar();
            Viewer.RescaleRestrictionNotice();
            ViewerB.RescaleRestrictionNotice();
            Viewer.SetAppScale(scale);
            ViewerB.SetAppScale(scale);
            FitRailToColumn();

            // Keep the sidebar's LOGICAL width constant across the change: the column and
            // the saved widths are screen px, so grow them with the scale (see SbPx above).
            double prev = _appScaleApplied;
            _appScaleApplied = scale;
            if (scale != prev && prev > 0)
            {
                double f = scale / prev;
                _savedPagesWidth    *= f;
                _savedOutlinesWidth *= f;
                _savedListPanelWidth *= f;
                _savedStripHeight *= f;
                if (_sidebarCol is { } col)
                {
                    if (col.Width.GridUnitType == GridUnitType.Pixel)
                        col.Width = new GridLength(col.Width.Value * f);
                    if (col.MinWidth > 0) col.MinWidth *= f;
                    if (!double.IsPositiveInfinity(col.MaxWidth)) col.MaxWidth *= f;
                }
                if (RailAway) HideRail(Autohide.IsOut);   // the rail itself got thicker or thinner
            }
        }

        // The readout goes out through SetStatusHeld, because the chrome resize re-runs the fit
        // pipeline and its page/zoom status would otherwise stomp it the same frame; it also lands
        // in the crash breadcrumb. The restore assigns directly: it puts a line back rather than
        // reporting something new.
        private System.Windows.Threading.DispatcherTimer? _pdfScaleHide;
        private string _pdfScaleStatusWas = string.Empty;
        private string _pdfScaleReadout   = string.Empty;

        partial void ShowAppScaleReadout(double scale, ref bool handled)
        {
            handled = true;
            if (_pdfScaleHide is null)
            {
                _pdfScaleHide = new System.Windows.Threading.DispatcherTimer(
                    System.Windows.Threading.DispatcherPriority.Normal)
                    { Interval = TimeSpan.FromSeconds(5) };
                _pdfScaleHide.Tick += (_, _) =>
                {
                    _pdfScaleHide!.Stop();
                    if (StatusText.Text == _pdfScaleReadout) StatusText.Text = _pdfScaleStatusWas;
                };
            }

            if (!_pdfScaleHide.IsEnabled) _pdfScaleStatusWas = StatusText.Text ?? "";
            _pdfScaleHide.Stop();

            _pdfScaleReadout = string.Format(CultureInfo.CurrentCulture, Loc("Str_St_AppSize"), (int)Math.Round(scale * 100));
            SetStatusHeld(_pdfScaleReadout);
            _pdfScaleHide.Start();
        }
    }
}
