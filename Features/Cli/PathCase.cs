namespace KillerPDF.Features;

/// <summary>How file paths compare: Windows file names ignore case, Linux ones do not, so there Report.pdf and
/// report.pdf are two files and one may be written beside the other.</summary>
internal static class PathCase
{
    internal static readonly StringComparison Comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    internal static readonly StringComparer Comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    internal static bool Same(string left, string right) => string.Equals(left, right, Comparison);
}
