namespace KillerPDF.Services;

/// <summary>How the zoom keys are written in a shortcut. Windows asks the keyboard layout; the toolkit here has no way to, so both are the plain signs.</summary>
internal static class KeyLayout
{
    internal static string ZoomInChar() => "+";
    internal static string ZoomOutChar() => "-";
}
