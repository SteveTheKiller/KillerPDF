using System.Windows;
using System.Windows.Media;

namespace KillerPDF.Controls;

/// <summary>Keeps what is drawn at the app's scale usable. A dialog's controls grow with the scale, so a
/// minimum size in plain pixels stops holding them, and a fixed field outgrows its own scroll area.</summary>
internal static class ScaledDialogFit
{
    /// <summary>The window's smallest size along one side: its own minimum, or what its content needs
    /// at this scale, and never more than the screen has.</summary>
    internal static double Minimum(double minimum, double contentAtFullSize, double scale, double workArea) =>
        Math.Min(Math.Max(minimum, contentAtFullSize * scale), workArea);

    /// <summary>The height of a text field in a scroll area, as near the wanted height as the area
    /// allows so the whole field can be brought into view.</summary>
    internal static double FieldHeight(double wanted, double lowest, double scrollAreaHeight) =>
        scrollAreaHeight <= 0 ? wanted : Math.Clamp(scrollAreaHeight, lowest, wanted);

    /// <summary>The scale the rail's icons are drawn at so they fit below its chevron.</summary>
    internal static double RailScale(double available, double natural) =>
        natural <= 0 || available >= natural ? 1 : Math.Max(available, 1) / natural;

    /// <summary>Letters are smooth at an app size other than 100%, and the window's own again when it is back.</summary>
    internal static void SmoothLetters(FrameworkElement host, double scale)
    {
        if (scale == 1.0)
        {
            host.ClearValue(TextOptions.TextFormattingModeProperty);
            // WPF hands a visual only a stated value, so clearing alone would leave the letters gray at 100%.
            TextOptions.SetTextRenderingMode(host, default);
            host.ClearValue(TextOptions.TextRenderingModeProperty);
        }
        else
        {
            TextOptions.SetTextFormattingMode(host, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(host, TextRenderingMode.Grayscale);
        }
    }
}
