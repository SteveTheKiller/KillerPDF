using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using KillerFamily.Accessibility;
using KillerFamily.Compat;
using KillerPDF.Controls;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;
using static KillerPDF.Linux.Tests.SaveGuardTests;

namespace KillerPDF.Linux.Tests
{
    /// <summary>As on Windows, the page and the lists have no focus ring around the whole of them. A button and a row keep theirs.</summary>
    public sealed class PaneRingTests
    {
        [Fact]
        public void ThePageAndTheThumbnailsHaveNoRingAndAButtonHasOne() => With("pane-ring", 612, (window, viewer, _) =>
        {
            var page = window.GetVisualDescendants().OfType<DocumentSurface>().First(s => s.IsEffectivelyVisible);
            var button = window.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && b.IsEffectivelyEnabled && b.Focusable);
            var list = window.GetVisualDescendants().OfType<Avalonia.Controls.ListBox>().First(l => l.IsEffectivelyVisible && l.ItemCount > 0);
            list.Focusable = true;

            Assert.Equal("", Ringed(window, page));
            Assert.Equal(button.GetType().Name, Ringed(window, button));
            Assert.Equal("", Ringed(window, list));
            var row = (Avalonia.Controls.Control)list.ContainerFromIndex(0)!;
            Assert.Equal(row.GetType().Name, Ringed(window, row));
        });

        [Fact]
        public void AFieldWhoseBorderShowsTheKeyboardHasNoRingEither() => With("field-ring", 612, (window, viewer, _) =>
        {
            var none = new Avalonia.Controls.Border { Focusable = true, Width = 80, Height = 40 };
            none.FocusVisualStyle = null;
            var some = new Avalonia.Controls.Border { Focusable = true, Width = 80, Height = 40 };
            var inside = window.GetVisualDescendants().OfType<Panel>().First(p => p.IsEffectivelyVisible && p is Avalonia.Controls.Grid);
            inside.Children.Add(none);
            inside.Children.Add(some);
            Wait(200);

            Assert.Equal("", Ringed(window, none));
            Assert.Equal("Border", Ringed(window, some));
        });

        /// <summary>What has a ring that shows, after the Tab key puts the keyboard on this.</summary>
        private static string Ringed(Avalonia.Controls.Window window, Avalonia.Controls.Control on)
        {
            Assert.True(on.Focus(NavigationMethod.Tab), on.GetType().Name + " takes no focus");
            Wait(200);
            return string.Join(" ", window.GetVisualDescendants().OfType<FocusRing>().Where(r => r.IsEffectivelyVisible)
                .Select(r => Avalonia.Controls.Primitives.AdornerLayer.GetAdornedElement(r)?.GetType().Name));
        }
    }
}
