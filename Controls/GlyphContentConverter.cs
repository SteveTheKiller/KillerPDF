using System;
using System.Globalization;
using System.Windows.Data;

namespace KillerPDF.Controls
{
    // True when a button's content is one icon glyph: a string of private use characters, which is
    // where Segoe MDL2 Assets and Segoe Fluent Icons keep their icons. SurfaceButton uses it to draw an
    // icon-only button as a Windows 98 toolbar button on 98SE (flat on its background, raised on hover,
    // sunk on press, like Explorer's Back and Copy), while a button with words stays a raised push
    // button. In its own file so Controls.xaml can declare it in any app.
    public sealed class GlyphContentConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            if (value is not string text || text.Length == 0 || text.Length > 2) return false;
            foreach (char c in text)
                if (c < 0xE000 || c > 0xF8FF) return false;
            return true;
        }

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
