using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace KillerPDF;

/// <summary>Page size, brightness and contrast, read from what scanimage -A says a scanner takes. Pure, so the tests link it.</summary>
internal static class ScanChoices
{
    // Width and height in millimeters, the unit scanimage takes for the scan area.
    private static readonly (string Name, double Width, double Height)[] Sizes =
        [("A4", 210, 297), ("A5", 148, 210), ("Letter", 215.9, 279.4), ("Legal", 215.9, 355.6)];

    /// <summary>A number option's range and setting, as in "    -x 0..215.9mm [215.9]" or "    --brightness -100..100% (in steps of 1) [0]".
    /// Null when the scanner has no such option or has no use for it now ([inactive]).</summary>
    internal static (double Least, double Most, double Current)? Range(string said, string option)
    {
        var line = Regex.Match(said, $@"^\s+{Regex.Escape(option)} (-?[\d.]+)\.\.(-?[\d.]+)[^\s(\[]*(?: \(in steps of [^)]*\))? \[(-?[\d.]+)\]\s*$", RegexOptions.Multiline);
        if (!line.Success) return null;
        static bool Number(Group group, out double value) => double.TryParse(group.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        return Number(line.Groups[1], out double least) && Number(line.Groups[2], out double most) && Number(line.Groups[3], out double current)
            ? (least, most, current) : null;
    }

    /// <summary>The paper sizes the scan area can hold, by their usual names.</summary>
    internal static IReadOnlyList<string> PageSizes(double width, double height) =>
        [.. Sizes.Where(size => size.Width <= width + 0.5 && size.Height <= height + 0.5).Select(size => size.Name)];

    /// <summary>What scanimage is told: a page size scans from the top corner, and none leaves the scanner's whole area.</summary>
    internal static IReadOnlyList<string> Arguments(string? size, int? brightness, int? contrast)
    {
        var job = new List<string>();
        if (Sizes.FirstOrDefault(one => one.Name == size) is { Name: not null } page)
            job.AddRange(["-l", "0", "-t", "0", "-x", Text(page.Width), "-y", Text(page.Height)]);
        if (brightness is int light) job.Add("--brightness=" + light.ToString(CultureInfo.InvariantCulture));
        if (contrast is int sharp) job.Add("--contrast=" + sharp.ToString(CultureInfo.InvariantCulture));
        return job;
    }

    /// <summary>The page size, brightness and contrast saved for a scanner ("size\nbrightness\ncontrast"), each kept only while
    /// the scanner still takes it; anything else is left to the scanner.</summary>
    internal static (string? Size, int? Brightness, int? Contrast) Restore(string? saved, string said)
    {
        string[] part = (saved ?? "").Split('\n');
        string? size = Range(said, "-x") is { } wide && Range(said, "-y") is { } tall && PageSizes(wide.Most, tall.Most).Contains(part[0]) ? part[0] : null;
        int? Level(string option, int at) => Range(said, option) is { } range && at < part.Length
            && int.TryParse(part[at], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int level) && level >= range.Least && level <= range.Most ? level : null;
        return (size, Level("--brightness", 1), Level("--contrast", 2));
    }

    private static string Text(double millimeters) => millimeters.ToString("0.###", CultureInfo.InvariantCulture);
}
