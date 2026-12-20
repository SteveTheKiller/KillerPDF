using System;
using System.Globalization;
using System.Windows;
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
        private const char LeftToRightMark = (char)0x200E, RightToLeftMark = (char)0x200F;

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
        /// So a label reads the way its name does. A name that mixes both ways keeps the window's direction, because
        /// its parts would change places, and so does one with no letters.
        /// Give a label that fills its room HorizontalAlignment="Left", so it still starts where its neighbors do.
        /// </summary>
        public static readonly DependencyProperty NameProperty = DependencyProperty.RegisterAttached(
            "Name", typeof(string), typeof(BidiText), new PropertyMetadata(null, OnNameChanged));

        public static string? GetName(DependencyObject element) => (string?)element.GetValue(NameProperty);
        public static void SetName(DependencyObject element, string? value) => element.SetValue(NameProperty, value);

        private static void OnNameChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not FrameworkElement label) return;
            string name = e.NewValue as string ?? "";
            bool? rightToLeft = ReadsRightToLeft(name);
            if (rightToLeft == false && !Array.Exists(name.ToCharArray(), InRightToLeftBlock)) label.FlowDirection = FlowDirection.LeftToRight;
            else if (rightToLeft == true && !Array.Exists(name.ToCharArray(), c => char.IsLetter(c) && !InRightToLeftBlock(c))) label.FlowDirection = FlowDirection.RightToLeft;
            else label.ClearValue(FrameworkElement.FlowDirectionProperty);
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

            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
                => throw new NotSupportedException();
        }
    }
}
