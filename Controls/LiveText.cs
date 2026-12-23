using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Threading;

namespace KillerFamily.Accessibility
{
    /// <summary>
    /// A text a screen reader says whenever it changes. AutomationProperties.LiveSetting only says how urgent a text is: WPF
    /// and the Linux port announce nothing until the change is raised, and this raises it. One line where the text is made:
    /// <code>LiveText.Announce(_status);</code>
    /// Leave it off a text that already raises LiveRegionChanged, or it is said twice.
    /// </summary>
    internal static class LiveText
    {
        // Long enough that typing and progress are said once, when they stop.
        private const int SettleMilliseconds = 600;

        private static readonly DependencyPropertyDescriptor Text =
            DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));

        public static void Announce(TextBlock region)
        {
            var settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(SettleMilliseconds) };
            settle.Tick += (_, _) =>
            {
                settle.Stop();
                if (region.IsVisible && !string.IsNullOrWhiteSpace(region.Text))
                    UIElementAutomationPeer.CreatePeerForElement(region)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            };
            EventHandler changed = (_, _) => { settle.Stop(); settle.Start(); };
            // Watched only while it is on screen, because WPF keeps every watched element alive.
            region.Loaded += (_, _) =>
            {
                Text.RemoveValueChanged(region, changed);
                Text.AddValueChanged(region, changed);
                settle.Start();   // what it says already
            };
            region.Unloaded += (_, _) =>
            {
                Text.RemoveValueChanged(region, changed);
                settle.Stop();
            };
        }
    }
}
