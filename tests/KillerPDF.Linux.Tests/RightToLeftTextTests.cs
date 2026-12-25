using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using KillerPDF.Services;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;

namespace KillerPDF.Linux.Tests
{
    /// <summary>Where the last sign of a text stands in a window that reads from right to left. Avalonia puts the period behind
    /// a name, a number or a place that is filled in on the right, although the sentence goes on to the left there.</summary>
    public sealed class RightToLeftTextTests
    {
        [Theory]
        [InlineData("Ar", "Str_Sign_NoStoreCert", null)]          // ... Windows.
        [InlineData("Ar", "Str_InsertPages_BadPage", 7)]          // ... {0}.
        [InlineData("Ar", "Str_Convert_Working", "report.docx")]  // ... {0}...
        [InlineData("Ar", "Str_Scan_DeviceError", 5)]             // ... ({0}).
        [InlineData("HeIL", "Str_Dlg_QuitMsg", null)]             // ... KillerPDF?
        [InlineData("HeIL", "Str_Macro_DeleteConfirm", "Clean")]  // ... "{0}"?
        [InlineData("FaIR", "Str_St_TextEditFontSubstituted", "Arial")]
        [InlineData("UrPK", "Str_Ocr_Region", null)]              // ... OCR...
        public void TheSignThatEndsATextStandsOnItsLeft(string language, string key, object? filled) => Run(() =>
        {
            string text = Text(language, key);
            if (filled is not null) text = string.Format(CultureInfo.InvariantCulture, text, filled, 2, 3);
            Assert.Equal(text.TrimEnd('\u200E', '\u200F')[^1], LeftmostSign(text));
        });

        [Fact]
        public void ATextThatEndsInItsOwnWordsOrIsEnglishStaysAsItIs() => Run(() =>
        {
            foreach (string language in new[] { "Ar", "EnUS" })
            {
                string text = Text(language, "Str_Dlg_UnsavedClose");
                Assert.DoesNotContain('\u200F', text);
                if (language == "Ar") Assert.Equal(text[^1], LeftmostSign(text.Split('\n')[^1]));
            }
        });

        // Cards cut the dots off a menu's text.
        [Fact]
        public void TheDotsOfAMenuItemCanStillBeCutOff() => Run(() =>
        {
            string text = Text("Ar", "Str_Menu_ConvertOffice");
            Assert.EndsWith("...", text, StringComparison.Ordinal);
            Assert.EndsWith("Excel", text.TrimEnd('.').TrimEnd('\u200F'), StringComparison.Ordinal);
        });

        /// <summary>A text as the app has it in this language.</summary>
        private static string Text(string language, string key)
        {
            LocaleManager.Apply(Enum.Parse<Locale>(language));
            try { return (string)Application.Current!.FindResource(key)!; }
            finally { LocaleManager.Apply(Locale.EnUS); }
        }

        /// <summary>The sign furthest to the left in the first line of a block that reads from right to left.</summary>
        private static char LeftmostSign(string text)
        {
            var block = new TextBlock { Text = text, FlowDirection = FlowDirection.RightToLeft, FontSize = 16 };
            block.Measure(new Size(4000, 100));
            block.Arrange(new Rect(0, 0, 4000, 100));
            // The line lists its pieces as they stand, from the left, and one that reads from left to right has its first sign there.
            foreach (var run in block.TextLayout.TextLines[0].TextRuns.OfType<ShapedTextRun>())
                if (run.Text.ToString().Trim('\u200E', '\u200F', '\n') is { Length: > 0 } piece) return piece[run.BidiLevel % 2 == 0 ? 0 : ^1];
            return default;
        }
    }
}
