using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerPDF.Controls;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>
/// The document tabs' strip, an even grid in a host as wide as its tabs, with the shared tab motion on it. A closed tab fades
/// out before it goes, and afterwards the strip is the one it would be without any motion. No window is opened.
/// </summary>
[Collection(nameof(ThemeStandInTests))]   // it turns the animations on and off, as the tests there do
public sealed class TabMotionTests
{
    [Fact]
    public void AClosedTabFadesFirstAndTheStripAtRestIsTheSame() => OnOwnThread(() =>
    {
        byte[] still = Close(moving: false, out bool goneAtOnce);
        byte[] rest = Close(moving: true, out bool goneBeforeTheFade);
        Assert.True(goneAtOnce);
        Assert.False(goneBeforeTheFade);
        Assert.Contains(still, value => value != 0);
        Assert.Equal(still, rest);
    });

    [Fact]
    public void TheViewerFadesOneTabAndClosesSeveralAtOnce()
    {
        string tabs = ShellSource.Read("Controls", "Viewer", "PdfViewer.Tabs.cs");
        string letGo = ShellSource.Between(tabs, "private void LetGo(DocumentSession s, bool fade)", "private void FinishClosingTabs()");
        Assert.Contains("TabGlide.Close(TabStrip, s, () => RemoveClosedTab(s));", letGo);
        Assert.Contains("CloseTab(s, fade: false);", ShellSource.Between(tabs, "private void CloseOtherTabs(", "private bool _closingTab;"));
        Assert.Contains("FinishClosingTabs();", ShellSource.Between(tabs, "private void CloseAllTabs()", "var docTabs"));
        Assert.Contains("TabGlide.Follow(TabStrip);", ShellSource.Read("Controls", "Viewer", "PdfViewer.TabStrip.cs"));
        // The window asks about unsaved changes with the tabs that are really left.
        string closing = ShellSource.Between(ShellSource.Read("Shell", "WindowChrome.cs"), "private void CommitEditorsForClose()", "CaptureActiveIfAny();");
        Assert.Contains("pane.FinishClosingTabsExt();", closing);
    }

    private static byte[] Close(bool moving, out bool goneAtOnce)
    {
        var names = new ObservableCollection<string>(["one", "two", "three", "four"]);
        var grid = new FrameworkElementFactory(typeof(UniformGrid));
        grid.SetValue(UniformGrid.RowsProperty, 1);
        var face = new FrameworkElementFactory(typeof(Border));
        face.SetValue(Border.BorderBrushProperty, Brushes.Black);
        face.SetValue(Border.BackgroundProperty, Brushes.Silver);
        face.SetValue(Border.BorderThicknessProperty, new Thickness(1, 1, 1, 0));
        var name = new FrameworkElementFactory(typeof(TextBlock));
        name.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding());
        face.AppendChild(name);
        var strip = new ItemsControl { ItemsPanel = new ItemsPanelTemplate(grid), ItemTemplate = new DataTemplate { VisualTree = face }, ItemsSource = names };
        var host = new Grid { HorizontalAlignment = HorizontalAlignment.Left, Width = 4 * 165, Children = { strip } };
        var root = new Grid { UseLayoutRounding = true, Children = { host } };
        var source = new NoWindow { RootVisual = root };
        bool before = Anim.Enabled;
        try
        {
            Anim.Enabled = moving;
            root.Measure(new Size(800, 30));
            root.Arrange(new Rect(0, 0, 800, 30));
            root.UpdateLayout();
            Assert.True(strip.IsVisible);
            TabGlide.Follow(strip);
            TabGlide.Close(strip, "two", () => { names.Remove("two"); host.Width = 3 * 165; });
            goneAtOnce = !names.Contains("two");
            var clock = Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < 5000 && names.Contains("two")) Pump(5);
            Assert.DoesNotContain("two", names);
            Pump(600);
            foreach (string left in names)
            {
                var tab = Assert.IsAssignableFrom<UIElement>(strip.ItemContainerGenerator.ContainerFromItem(left));
                Assert.Equal(1, tab.Opacity);
                Assert.True(tab.RenderTransform is null || tab.RenderTransform.Value.IsIdentity);
                Assert.False(tab.HasAnimatedProperties);
            }
            var picture = new RenderTargetBitmap(800, 30, 96, 96, PixelFormats.Pbgra32);
            picture.Render(root);
            var pixels = new byte[800 * 30 * 4];
            picture.CopyPixels(pixels, 800 * 4, 0);
            return pixels;
        }
        finally
        {
            Anim.Enabled = before;
            source.RootVisual = null;
        }
    }

    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(milliseconds), DispatcherPriority.Background, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }

    private static void OnOwnThread(Action check)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { check(); }
            catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(60)), "The tabs took too long.");
        if (failure != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    // Enough for WPF to lay the strip out, call it visible and run its animations.
    private sealed class NoWindow : PresentationSource
    {
        private Visual? _root;
        public override Visual? RootVisual
        {
            get => _root;
            set { Visual? old = _root; _root = value; RootChanged(old, value); }
        }
        public override bool IsDisposed => false;
        protected override CompositionTarget? GetCompositionTargetCore() => null;
    }
}
