using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace KillerPDF.Controls
{
    /// <summary>
    /// A left or right arrow from the icon font that points the way it goes on screen. A right-to-left window puts a
    /// button on its other side but draws the font's glyphs as they are, so there the left and right arrows trade
    /// places. Set Glyph to the arrow as it looks left to right; any other glyph is shown unchanged. It follows the
    /// element's own direction, so a language switch turns it and a part that stays left to right keeps its arrow.
    /// It sets the text of a TextBlock or the content of a button, so nothing else may set that property.
    /// </summary>
    public static class SideArrow
    {
        private const char ChevronLeft = (char)0xE76B, ChevronRight = (char)0xE76C;
        private const char ArrowLeft = (char)0xE72B, ArrowRight = (char)0xE72A;

        public static readonly DependencyProperty GlyphProperty = DependencyProperty.RegisterAttached(
            "Glyph", typeof(string), typeof(SideArrow), new PropertyMetadata(null, OnGlyphChanged));

        public static string? GetGlyph(DependencyObject element) => (string?)element.GetValue(GlyphProperty);
        public static void SetGlyph(DependencyObject element, string? value) => element.SetValue(GlyphProperty, value);

        internal static string For(string glyph, FlowDirection flow)
        {
            if (flow != FlowDirection.RightToLeft || glyph.Length != 1) return glyph;
            return glyph[0] switch
            {
                ChevronLeft => ChevronRight.ToString(),
                ChevronRight => ChevronLeft.ToString(),
                ArrowLeft => ArrowRight.ToString(),
                ArrowRight => ArrowLeft.ToString(),
                _ => glyph,
            };
        }

        private static void OnGlyphChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
        {
            DependencyProperty shown = element is TextBlock ? TextBlock.TextProperty : ContentControl.ContentProperty;
            if (e.NewValue is not string glyph) { element.ClearValue(shown); return; }
            BindingOperations.SetBinding(element, shown, new Binding(nameof(FrameworkElement.FlowDirection))
            {
                RelativeSource = RelativeSource.Self,
                Converter = Facing.Instance,
                ConverterParameter = glyph,
            });
        }

        private sealed class Facing : IValueConverter
        {
            internal static readonly Facing Instance = new();

            public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
                parameter is string arrow && value is FlowDirection reading ? For(arrow, reading) : DependencyProperty.UnsetValue;

            public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
                throw new NotSupportedException();
        }
    }
}
