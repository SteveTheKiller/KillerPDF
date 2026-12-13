using SkiaSharp;

namespace KillerPDF.Services;

/// <summary>Turns a signature's outline and writes it back as path text. The drawing library reads and writes that text itself.</summary>
internal static class OutlineTurn
{
    internal static string Apply(string data, Matrix turn)
    {
        // The fill rule WPF writes in front of the outline is not part of the path itself.
        string text = data.TrimStart(), rule = text.Length > 1 && text[0] is 'F' or 'f' ? text[..2] : "";
        using var path = SKPath.ParseSvgPathData(text[rule.Length..]) ?? throw new FormatException("Unreadable outline");
        path.Transform(new SKMatrix((float)turn.M11, (float)turn.M21, (float)turn.M31, (float)turn.M12, (float)turn.M22, (float)turn.M32, 0, 0, 1));
        return rule + path.ToSvgPathData();
    }
}
