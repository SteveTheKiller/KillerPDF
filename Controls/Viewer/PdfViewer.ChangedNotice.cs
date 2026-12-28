using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace KillerPDF.Controls
{
    // The changed file notice. When another program saves over the open file, this bar says so and offers Reload. It
    // never opens a window and never takes the keyboard. It is about the tab in front, so a tab in the background is
    // looked at when it comes forward.
    public partial class PdfViewer
    {
        private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(2);
        private Border? _changedNotice;
        private TextBlock? _changedMessage;
        private DispatcherTimer? _lookTimer;
        private bool _looking;

        private void InitializeChangedNotice()
        {
            _lookTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = LookEvery };
            _lookTimer.Tick += (_, _) => LookAtFile();
            Loaded += (_, _) => _lookTimer.Start();
            Unloaded += (_, _) => _lookTimer.Stop();
            // The event comes before the tab's file has taken the place of the last tab's.
            ActiveSessionChanged += () => Dispatcher.BeginInvoke(LookAtFile, DispatcherPriority.Background);
        }

        private async void LookAtFile()
        {
            if (_looking || !IsVisible || Window.GetWindow(this) is not { WindowState: not WindowState.Minimized }) return;
            if (_active is not { HasReadDocument: true, LoadPending: false } session
                || _originalFile is not { Length: > 0 } path || _loadedRevision is not { } read)
            {
                UpdateChangedNotice();
                return;
            }
            _looking = true;
            Services.FileRevision? newer;
            // Off this thread, because a network folder can take its time to answer.
            try { newer = await System.Threading.Tasks.Task.Run(() => session.DiskLook.Look(path, read, DateTime.UtcNow)); }
            finally { _looking = false; }
            // A save, a reload or another tab may have come in between. The next look sees what is there then.
            if (!ReferenceEquals(session, _active) || _loadedRevision != read || _originalFile != path) return;
            session.NewerOnDisk = newer;
            UpdateChangedNotice();
        }

        internal void DismissChangedNotice()
        {
            _active?.DismissedOnDisk = _active.NewerOnDisk?.Sha256;
            UpdateChangedNotice();
        }

        private void RescaleChangedNotice()
        {
            if (_changedNotice is not null && _changedMessage is not null)
                NoticePlacement.Fit(_changedNotice, _changedMessage, KillerFamily.Windowing.DialogScale.Of(Window.GetWindow(this)));
        }

        // Under the read-only bar or the book bar when one of them is there, and clear of the find bar.
        private void PlaceChangedNotice()
        {
            if (_changedNotice is not { Visibility: Visibility.Visible } notice) return;
            foreach (Border? other in new[] { _restrictionNotice, _nativeNotice })
                if (other is { Visibility: Visibility.Visible } && VisualTreeHelper.GetParent(notice) is Visual pane)
                {
                    double under = other.TransformToAncestor(pane).TransformBounds(new Rect(other.RenderSize)).Bottom;
                    if (Math.Abs(notice.Margin.Top - under) > 0.5) notice.Margin = new Thickness(0, under, 0, 0);
                    return;
                }
            NoticePlacement.Place(notice, Host?.SearchBar);
        }

        private void UpdateChangedNotice()
        {
            if (_active is not { HasReadDocument: true, NewerOnDisk: { } newer } session || newer.Sha256 == session.DismissedOnDisk
                || newer.Sha256 == _loadedRevision?.Sha256)
            {
                if (_changedNotice is not null) _changedNotice.Visibility = Visibility.Collapsed;
                return;
            }
            bool appearing = _changedNotice is not { Visibility: Visibility.Visible };
            if (_changedNotice is null)
            {
                if (PagePreviewPanel.Parent is not Grid previewArea || Host is null) return;
                (_changedNotice, _changedMessage, _) = BuildNoticeBar(Host, "\uE72C", "Str_Btn_Reload", ReloadActive, DismissChangedNotice);
                AutomationProperties.SetLiveSetting(_changedMessage, AutomationLiveSetting.Polite);
                previewArea.Children.Add(_changedNotice);
                _changedNotice.LayoutUpdated += (_, _) => PlaceChangedNotice();
                previewArea.SizeChanged += (_, _) => Dispatcher.BeginInvoke(RescaleChangedNotice, DispatcherPriority.Loaded);
            }
            _changedMessage!.Text = string.Format(Loc("Str_ChangedOnDisk"), System.IO.Path.GetFileName(_originalFile));
            RescaleChangedNotice();
            _changedNotice.Visibility = Visibility.Visible;
            if (!appearing) return;
            Anim.FadeIn(_changedNotice);
            Dispatcher.BeginInvoke(() => UIElementAutomationPeer.CreatePeerForElement(_changedMessage)
                ?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged), DispatcherPriority.Background);
        }

        private void ReloadActive()
        {
            Host?.FocusViewer(this);
            CommitActiveTextBox();
            if (_active is not { OriginalFile: { } path } session) return;
            CaptureSessionState(session);
            if (!session.IsDirty || AsksToReload(session)) Reload(session, path);
        }
    }
}
