using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using KillerPDF.Controls;
using KillerPDF.Services;
using KillerPDF.Shell;
using KillerPdf.Engine.Authoring;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;

namespace KillerPDF.Linux.Tests
{
    /// <summary>Autohide rail: a folded sidebar's icons leave the window, and come back over the page at that edge.</summary>
    public sealed class RailAutohideTests
    {
        [Theory]
        [InlineData("Left", "1")]
        [InlineData("Right", "1")]
        [InlineData("Top", "1")]
        [InlineData("Bottom", "1")]
        [InlineData("Left", "1.25")]
        [InlineData("Bottom", "1.25")]
        public void AFoldedRailLeavesAndComesBackWithoutMovingThePage(string side, string scale) => Run(() =>
        {
            var window = Open(side, scale, autohide: true);
            try
            {
                double rail = (side is "Top" or "Bottom" ? 28 : 24) * double.Parse(scale, System.Globalization.CultureInfo.InvariantCulture);
                Rect open = Place(window, Document(window));
                Toggle(window); Wait(600);
                Rect strip = Place(window, Named(window, "SidebarToggleStrip"));
                Assert.Equal(rail, side is "Top" or "Bottom" ? strip.Height : strip.Width, 1);
                Assert.True(Shown(window), "the rail left at once");
                Wait(1200);
                Assert.False(Shown(window), "the rail is still there");

                // The page has the rail's room now, and keeps this place from here on.
                Rect folded = Place(window, Document(window));
                Assert.Equal(side switch { "Left" => 4, "Right" => window.Width - 4, "Top" => strip.Top, _ => strip.Bottom },
                    side switch { "Left" => folded.Left, "Right" => folded.Right, "Top" => folded.Top, _ => folded.Bottom }, 1.5);
                Point edge = side switch
                {
                    "Left" => new(2, strip.Center.Y), "Right" => new(window.Width - 2, strip.Center.Y),
                    "Top" => new(strip.Center.X, strip.Top + 2), _ => new(strip.Center.X, strip.Bottom - 2),
                };
                window.MouseMove(new(edge.X, edge.Y + (side == "Top" ? 200 : side == "Bottom" ? -200 : 0) + (side is "Left" or "Right" ? 1 : 0)));
                window.MouseMove(edge); Wait(900);
                Assert.True(Shown(window), "resting at the edge didn't bring the rail");
                Rect back = Place(window, Named(window, "SidebarToggleStrip"));
                Assert.Equal((strip.X, strip.Y, strip.Width, strip.Height), (back.X, back.Y, back.Width, back.Height));
                Assert.Equal(folded, Place(window, Document(window)));

                window.MouseMove(new(window.Width / 2, window.Height / 2)); Wait(1200);
                Assert.False(Shown(window), "the rail stayed after the mouse left");
                Assert.Equal(folded, Place(window, Document(window)));

                Toggle(window); Wait(700);
                Assert.True(Shown(window));
                Assert.Equal(open, Place(window, Document(window)));
            }
            finally { Close(window); }
        });

        [Fact]
        public void TheCardTurnsItOnAndOffAndAnotherSideKeepsIt() => Run(() =>
        {
            var window = Open("Left", "1", autohide: false);
            try
            {
                Toggle(window); Wait(1500);
                Assert.True(Shown(window), "it is off until somebody turns it on");
                Rect usual = Place(window, Document(window));

                Pick(window, "Autohide rail"); Wait(1500);
                Assert.Equal("1", App.GetSetting("SidebarRailAutohide"));
                Assert.False(Shown(window));
                Assert.Equal(usual.Left - 20, Place(window, Document(window)).Left, 1);   // 24 for the rail, less the 4 beside the window's edge

                Pick(window, "Right"); Wait(1500);
                Assert.False(Shown(window));
                Assert.Equal(window.Width - 5, Place(window, Document(window)).Right, 1);   // and one for the window's own line
                Pick(window, "Left"); Wait(300);

                // 98SE has no room beside the document, and the other themes get theirs back.
                double gap = Place(window, Document(window)).Left;
                ThemeManager.Apply(Theme.SE98); Wait(500);
                Assert.True(Place(window, Document(window)).Left < gap);
                ThemeManager.Apply(Theme.Dark); Wait(500);
                Assert.Equal(gap, Place(window, Document(window)).Left, 1);

                Pick(window, "Autohide rail"); Wait(500);
                Assert.Equal("0", App.GetSetting("SidebarRailAutohide"));
                Assert.True(Shown(window));
                Assert.Equal(usual, Place(window, Document(window)));
            }
            finally { Close(window); }
        });

        [Fact]
        public void FullScreenAndTheEmptyWindowKeepItAway() => Run(() =>
        {
            var window = Open("Left", "1", autohide: true);
            try
            {
                Toggle(window); Wait(1500);
                Rect folded = Place(window, Document(window));
                Call(window, "ToggleFullScreen"); Wait(900);
                Call(window, "ToggleFullScreen"); Wait(1500);
                Assert.False(Shown(window));
                Assert.Equal(folded, Place(window, Document(window)));
            }
            finally { Close(window); }

            // With nothing open the sidebar folds by itself, and the rail starts away.
            App.SetSetting("SidebarRailAutohide", "1");
            window = new MainWindow(Array.Empty<string>()) { Width = 1000, Height = 700 };
            window.Show(); Wait(300);
            try { Assert.False(Shown(window)); }
            finally { Close(window); }
        });

        private static MainWindow Open(string side, string scale, bool autohide)
        {
            App.SetSetting("RememberChoiceLocked", "1"); App.SetSetting("WhatsNewSeen", "99");
            App.SetSetting("SidebarSide", side); App.SetSetting("AppScale", scale); App.SetSetting("SidebarCollapsed", "0");
            App.SetSetting("SidebarRailAutohide", autohide ? "1" : "0");
            string file = Path.Combine(Folder, Guid.NewGuid().ToString("N") + ".pdf");
            File.WriteAllBytes(file, new PdfDocumentBuilder().AddBlankPage(612, 792).AddBlankPage(612, 792).Build());
            var window = new MainWindow([file]) { Width = 1000, Height = 700 };
            window.Show(); Wait(1500); Rest();
            return window;
        }

        private static void Close(MainWindow window)
        {
            window.Close(); Wait(300);
            App.SetSetting("SidebarSide", "Left"); App.SetSetting("AppScale", "1"); App.SetSetting("SidebarCollapsed", "0"); App.SetSetting("SidebarRailAutohide", "0");
        }

        private static Control Named(Window window, string name) => window.GetVisualDescendants().OfType<Control>().First(c => c.Name == name);
        private static Control Document(Window window) => window.GetVisualDescendants().OfType<PdfViewer>().First(v => v.IsEffectivelyVisible);
        private static Rect Place(Window window, Control control) => new Rect(control.Bounds.Size).TransformToAABB(control.TransformToVisual(window)!.Value);
        private static bool Shown(Window window) => Named(window, "SidebarToggleStrip").GetSelfAndVisualAncestors().All(v => v.IsVisible && v.Opacity > 0);
        private static void Toggle(Window window) => Named(window, "SidebarToggleBtn").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        private static void Call(MainWindow window, string method, params object[] with)
            => typeof(MainWindow).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, with);

        /// <summary>Picks a tile of the sidebar's card.</summary>
        private static void Pick(MainWindow window, string tile)
        {
            var menu = new KillerFamily.Compat.ContextMenu();
            Call(window, "AppendSidebarSideSection", menu);
            menu.PlacementTarget = window;
            menu.IsOpen = true; Wait(500);
            var top = TopLevel.GetTopLevel(menu) ?? window;
            top.GetVisualDescendants().OfType<Button>().First(b => Avalonia.Automation.AutomationProperties.GetName(b) == tile).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Wait(300);
        }
    }
}
