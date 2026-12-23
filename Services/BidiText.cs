using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace KillerPDF.Services
{
    /// <summary>
    /// Keeps a file, folder or tab name, a size or a date in its own reading order inside a window
    /// that reads the other way. Brackets, colons and digits take their direction from their
    /// neighbors, so in a right-to-left window "Local Disk (C:)" drew as "(:Local Disk (C" and
    /// "78 KB" as "KB 78". Explorer wraps each name in zero-width marks of the name's own direction;
    /// this does the same. The marks are invisible and change nothing in a left-to-right window. Use
    /// it for display only, never for a name that is copied, compared or written back.
    /// </summary>
    // Public so XAML's x:Static resolves it from BAML.
    public static class BidiText
    {
        private const char LeftToRightMark = (char)0x200E, RightToLeftMark = (char)0x200F, Ellipsis = (char)0x2026;

        /// <summary>For names and sizes: the first letter decides.</summary>
        public static readonly IValueConverter Converter = new MarkConverter(Isolate);

        /// <summary>For dates written in the Windows format.</summary>
        public static readonly IValueConverter DateConverter = new MarkConverter(Date);

        /// <summary>For dates and numbers written the same way whatever Windows is set to, such as 2026-12-13 18:45.</summary>
        public static readonly IValueConverter NumberConverter = new MarkConverter(LeftToRight);

        /// <summary>
        /// The name a label shows. The marks order a name's letters but not its "...", which a cut-off line puts at
        /// the end of the label's own direction: in a right-to-left window "Quarterly report" became "...Quarterly re",
        /// and in a left-to-right one a long Arabic name had its dots beside its first word.
        /// So a label reads the way its name does. A name that mixes both ways, such as an Arabic one ending in
        /// ".pdf", does that only while it is cut off in a part that reads the way it starts. One that fits keeps the
        /// window's direction, because turning it would move its parts around.
        /// Give a label that fills its room HorizontalAlignment="Left", so it still starts where its neighbors do.
        /// </summary>
        public static readonly DependencyProperty NameProperty = DependencyProperty.RegisterAttached(
            "Name", typeof(string), typeof(BidiText), new PropertyMetadata(null, OnNameChanged));

        public static string? GetName(DependencyObject element) => (string?)element.GetValue(NameProperty);
        public static void SetName(DependencyObject element, string? value) => element.SetValue(NameProperty, value);

        private static void OnNameChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not FrameworkElement label) return;
            label.SizeChanged -= OnSizeChanged;
            var (leftToRight, rightToLeft) = Directions(e.NewValue as string);
            if (leftToRight != rightToLeft)
            {
                label.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
                return;
            }
            if (!leftToRight || label is not TextBlock text) { label.ClearValue(FrameworkElement.FlowDirectionProperty); return; }
            // A long name is most likely cut off, so it starts out turned. Guessing right saves laying it out twice.
            Turn(text, GetName(text)!.Length > 30);
            // Only a name that mixes both ways depends on its room, so no other name is ever measured here.
            text.SizeChanged += OnSizeChanged;
            // A label that already shows another name may keep its size, so this one is looked at after the next layout too.
            if (text.ActualWidth > 0) FollowAfterLayout(text);
        }

        private static void OnSizeChanged(object? sender, SizeChangedEventArgs e) { if (sender is TextBlock text) FollowAfterLayout(text); }

#if NET48 || WINDOWS
        [ThreadStatic] private static System.Collections.Generic.List<TextBlock>? _waiting;
#endif

        private static void FollowAfterLayout(TextBlock label)
        {
            EventHandler? settled = null;
#if NET48 || WINDOWS
            // WPF lays everything out again after each handler that changes something, so a folder's names turn together.
            if (_waiting != null) { _waiting.Add(label); return; }
            var names = _waiting = new() { label };
            settled = (_, _) => { label.LayoutUpdated -= settled; _waiting = null; foreach (var name in names) FollowRoom(name); };
#else
            settled = (_, _) => { label.LayoutUpdated -= settled; FollowRoom(label); };
#endif
            label.LayoutUpdated += settled;
        }

        // Turning a label leaves its text as long as it was and its room as wide, so this never sets off another turn.
        private static void FollowRoom(TextBlock label)
        {
            if (Directions(GetName(label)) is (true, true)) Turn(label, IsCutOffInItsOwnDirection(label));   // or it has been given another name since
        }

        private static void Turn(TextBlock label, bool itsOwnWay)
        {
            var before = label.FlowDirection;
            var direction = ReadsRightToLeft(GetName(label)) == true ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            if (!itsOwnWay) label.ClearValue(FrameworkElement.FlowDirectionProperty);
#if NET48 || WINDOWS
            // Giving a label the direction it already has would still make WPF lay it out again.
            else if (label.ReadLocalValue(FrameworkElement.FlowDirectionProperty) is FlowDirection now && now == direction) return;
#endif
            else label.FlowDirection = direction;
            // A label that keeps its place would otherwise keep the mirroring of its last direction and show backwards.
            if (label.FlowDirection != before) label.InvalidateArrange();
        }

        // Whether a name is cut off in a part that reads the way the name starts. Cut off in a part that reads the other
        // way, such as the Arabic in "Report" and a long Arabic title, the window's own order already has it right: the
        // dots stand beside the last letter shown. What a label shows is counted, because nothing reports a cut-off text.
        private static bool IsCutOffInItsOwnDirection(TextBlock label)
        {
            int shown = 0, dots = 0, letters = 0;
#if NET48 || WINDOWS
            if (System.Windows.Media.VisualTreeHelper.GetDrawing(label) is not { } picture) return false;
            Look(picture);
            void Look(System.Windows.Media.Drawing drawing)
            {
                if (drawing is System.Windows.Media.DrawingGroup group) foreach (var part in group.Children) Look(part);
                else if (drawing is System.Windows.Media.GlyphRunDrawing { GlyphRun.Characters: { } drawn }) foreach (char c in drawn) Count(c);
            }
#else
            foreach (var line in label.TextLayout.TextLines)
                foreach (var run in line.TextRuns)
                    foreach (char c in run.Text.Span) Count(c);
#endif
            void Count(char c) { if (char.IsLetterOrDigit(c)) shown++; else if (c == Ellipsis) dots++; }

            bool? starts = null, ends = null;
            foreach (char c in label.Text ?? "")
            {
                if (c == Ellipsis) dots--;
                if (!char.IsLetterOrDigit(c)) continue;
                letters++;
                if (!char.IsLetter(c)) continue;
                starts ??= InRightToLeftBlock(c);
                if (letters <= shown) ends = InRightToLeftBlock(c);
            }
            return (shown < letters || dots > 0) && (ends ?? starts) == starts;
        }

        // Which ways a name's parts read: one of them, both, or neither for one such as "---". Digits read left to
        // right, and Arabic ones are set from right to left. Beside letters they follow the letters.
        private static (bool LeftToRight, bool RightToLeft) Directions(string? name)
        {
            bool left = false, right = false, digits = false, arabicDigits = false;
            foreach (char c in name ?? "")
                if (char.IsLetter(c)) { if (InRightToLeftBlock(c)) right = true; else left = true; }
                else if (char.IsDigit(c)) { if (InRightToLeftBlock(c)) arabicDigits = true; else digits = true; }
            return left || right ? (left, right) : arabicDigits ? (false, true) : (digits, false);
        }

        internal static string? Isolate(string? text)
        {
            if (ReadsRightToLeft(text) is not { } rightToLeft) return text;
            return rightToLeft ? RightToLeftMark + text + RightToLeftMark : LeftToRight(text);
        }

        /// <summary>Which way a text reads, or null when it has no letter to go by. The first letter decides, as the
        /// Unicode first-strong rule does. Digits, including Arabic-Indic ones, are weak and never decide.</summary>
        internal static bool? ReadsRightToLeft(string? text)
        {
            foreach (char c in text ?? "")
                if (char.IsLetter(c)) return InRightToLeftBlock(c);
            return null;
        }

        internal static string? LeftToRight(string? text)
            => string.IsNullOrEmpty(text) ? text : LeftToRightMark + text + LeftToRightMark;

        /// <summary>
        /// A date and time written in the Windows format. A 24-hour one has no letter to go by, so a format that
        /// reads left to right is always marked. One that reads right to left already sits right in such a window,
        /// and in any other window it keeps the window's order.
        /// </summary>
        internal static string? Date(string? text)
            => CultureInfo.CurrentCulture.TextInfo.IsRightToLeft ? text : LeftToRight(text);

        // The strong right-to-left blocks: Hebrew, Arabic, Syriac, Thaana, NKo, Samaritan,
        // Mandaic, Arabic Extended and the Hebrew and Arabic presentation forms.
        private static bool InRightToLeftBlock(char c) =>
            (c >= 0x0590 && c <= 0x08FF) || (c >= 0xFB1D && c <= 0xFDFF) || (c >= 0xFE70 && c <= 0xFEFF);

        private sealed class MarkConverter(Func<string?, string?> mark) : IValueConverter
        {
            public object? Convert(object? value, Type targetType, object? parameter, CultureInfo? culture)
                => value is string text ? mark(text) : value;

            public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
                => throw new NotSupportedException();
        }
    }
}
