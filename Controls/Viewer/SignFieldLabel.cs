using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace KillerPDF.Controls;

/// <summary>The word on an empty signature or initials field, such as "Sign".</summary>
internal static class SignFieldLabel
{
    private const double LargestPoints = 14;

    /// <param name="height">The field's height on the page's canvas.</param>
    /// <param name="scale">Canvas units per PDF point. The canvas is much finer than the page, so a size in plain
    /// units would come out tiny.</param>
    internal static Viewbox Build(string text, double height, double scale, Brush color) => new()
    {
        // A long word in a narrow field gets smaller instead of losing its end.
        StretchDirection = StretchDirection.DownOnly,
        Stretch = Stretch.Uniform,
        IsHitTestVisible = false,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock
        {
            Text = text,
            FontSize = Math.Max(1, Math.Min(height * 0.5, LargestPoints * (scale > 0 ? scale : 1))),
            FontWeight = FontWeights.SemiBold,
            Foreground = color
        }
    };
}
