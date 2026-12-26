using System;
using System.IO;
using Xunit;

namespace KillerPDF.Tests
{
    // Trash Polka Yellow fills RowSelectedBrush with the bright yellow itself, so anything that stays filled
    // with it while a mode is on takes TileCheckedTextBrush where the theme states one, like a checked tile.
    public class SelectedFillTextTests
    {
        private static string Source(params string[] parts)
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "KillerPDF.sln"))) dir = dir.Parent;
            return File.ReadAllText(Path.Combine([dir!.FullName, .. parts]));
        }

        [Fact]
        public void BookLayoutButtonTakesTheCheckedTextWhileOn()
        {
            string menu = Source("Shell", "ContextMenu.cs");
            int book = menu.IndexOf("if (Controls.PdfViewer.BookMode)", StringComparison.Ordinal);
            Assert.True(book > 0);
            string block = menu[book..menu.IndexOf("buttons.Children.Add(book);", book, StringComparison.Ordinal)];
            Assert.Contains("TileCheckedTextBrush", block);
        }

        [Fact]
        public void ArmedColorPickerButtonsTakeTheKitsOnState()
        {
            // The kit's own "on" fill comes with the text that reads on it: SurfaceToggle for Replace, SurfaceButton's
            // Tag for the eyedropper. Neither paints itself.
            string picker = Source("Controls", "ColorPickerDialog.cs");
            Assert.Contains("\"SurfaceToggle\"", picker);
            Assert.Contains("_eyedropBtn.Tag = \"on\"", picker);
            Assert.Contains("CrosshairIcon(\"SelectionFg\")", picker);
            // Under the pointer only the crosshair changes in code, to the words' color.
            Assert.DoesNotContain("Background = R(", picker[picker.IndexOf("_eyedropBtn.MouseEnter", StringComparison.Ordinal)..picker.IndexOf("_eyedropBtn.Click", StringComparison.Ordinal)]);
            Assert.DoesNotContain("CrosshairIcon(\"PrimaryBrush\")", picker);
        }
    }
}
