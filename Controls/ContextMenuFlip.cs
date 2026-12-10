using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace KillerPDF.Controls
{
    // The shared ContextMenu template (Controls.xaml) wraps the card in a transparent shadow
    // halo, and the style's HorizontalOffset/VerticalOffset pull the popup back so the CARD
    // lands 5px off the pointer tip. Those offsets only line up when the menu opens the usual
    // way: down, and away from the reading start. Near a screen edge WPF opens the menu the other
    // way, the offsets are not mirrored, and the halo ends up between the card and the pointer:
    // the card floated about 40px off the pointer.
    //
    // Register once at startup (App.OnStartup), for every ContextMenu. When a mouse-opened menu
    // has flipped, the offset on the flipped axis is corrected so that card edge sits the same
    // 5px from the pointer. Menus that open normally, keyboard-opened menus and menus with an
    // explicit placement are left alone. Closing restores the offsets the menu had before.
    internal static class ContextMenuFlip
    {
        internal static void Register()
        {
            EventManager.RegisterClassHandler(typeof(ContextMenu), ContextMenu.OpenedEvent,
                new RoutedEventHandler(OnOpened));
            EventManager.RegisterClassHandler(typeof(ContextMenu), ContextMenu.ClosedEvent,
                new RoutedEventHandler(OnClosed));
        }

        private static readonly ConditionalWeakTable<ContextMenu, object[]> Saved = new();

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X; public int Y; }

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT p);

        private static void OnOpened(object sender, RoutedEventArgs e)
        {
            if (sender is not ContextMenu cm || e.OriginalSource != cm) return;
            if (cm.Placement != PlacementMode.MousePoint) return;
            if (InputManager.Current.MostRecentInputDevice is not MouseDevice) return;

            // Measured once the popup has been positioned and laid out.
            cm.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => Correct(cm)));
        }

        private static void Correct(ContextMenu cm)
        {
            if (!cm.IsOpen) return;
            if (cm.Template?.FindName("MenuRoot", cm) is not FrameworkElement card) return;
            if (card.ActualWidth <= 0 || card.ActualHeight <= 0) return;
            var source = PresentationSource.FromVisual(card);
            if (source?.CompositionTarget == null || !GetCursorPos(out var cursor)) return;

            // The card's screen edges from two opposite corners. A right-to-left card is mirrored,
            // so its own (width, height) corner is its bottom-LEFT on screen; reading that as the
            // bottom-right makes every ordinary right-to-left menu look flipped.
            Point a = card.PointToScreen(new Point(0, 0));
            Point b = card.PointToScreen(new Point(card.ActualWidth, card.ActualHeight));
            double left = Math.Min(a.X, b.X), right = Math.Max(a.X, b.X), bottom = Math.Max(a.Y, b.Y);
            var toDip = source.CompositionTarget.TransformFromDevice;
            // The family gap between the pointer and the card's near edge (the style's offsets give
            // the same 5 to a menu that opens the usual way).
            double gap = Gap * source.CompositionTarget.TransformToDevice.M11;

            // A menu opens away from the reading start: rightward left to right, leftward right to
            // left. Flipped means WPF had to open it the other way at a screen edge.
            bool rightToLeft = cm.FlowDirection == FlowDirection.RightToLeft;
            bool flipUp   = bottom <= cursor.Y;
            bool flipSide = rightToLeft ? left >= cursor.X : right <= cursor.X;
            if (!flipUp && !flipSide) return;

            // Remember whatever the menu had before, so closing puts exactly that back.
            Saved.Remove(cm);
            Saved.Add(cm, new object[] { cm.ReadLocalValue(ContextMenu.HorizontalOffsetProperty),
                                         cm.ReadLocalValue(ContextMenu.VerticalOffsetProperty) });

            // Flipped up: the whole card sits above the pointer. Move it down so its bottom
            // edge sits the gap above the pointer tip.
            if (flipUp)
            {
                double dy = toDip.Transform(new Vector(0, cursor.Y - gap - bottom)).Y;
                cm.VerticalOffset += dy;
            }

            // Flipped sideways: the whole card sits on the far side of the pointer. Same
            // correction across. WPF adds a mouse menu's offset unmirrored, so a plain screen
            // difference moves it in either direction.
            if (flipSide)
            {
                double edge = rightToLeft ? left - gap : right + gap;
                double dx = toDip.Transform(new Vector(cursor.X - edge, 0)).X;
                cm.HorizontalOffset += dx;
            }
        }

        /// <summary>The family gap between the pointer and a menu card, in device-independent pixels.</summary>
        internal const double Gap = 5;

        private static void OnClosed(object sender, RoutedEventArgs e)
        {
            if (sender is not ContextMenu cm || e.OriginalSource != cm) return;
            if (!Saved.TryGetValue(cm, out var old)) return;
            Saved.Remove(cm);
            Restore(cm, ContextMenu.HorizontalOffsetProperty, old[0]);
            Restore(cm, ContextMenu.VerticalOffsetProperty, old[1]);
        }

        private static void Restore(ContextMenu cm, DependencyProperty dp, object local)
        {
            if (local == DependencyProperty.UnsetValue) cm.ClearValue(dp);
            else cm.SetValue(dp, local);
        }
    }
}
