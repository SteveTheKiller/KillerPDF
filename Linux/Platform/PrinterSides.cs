using System;
using System.Collections.Generic;
using System.Linq;

namespace KillerPDF;

internal enum PrinterSide { One, Long, Short }

/// <summary>Whether a printer can print on both sides, read from one line of lpoptions -l. Pure, so the tests link it.</summary>
internal static class PrinterSides
{
    // The driver options CUPS turns a job's sides=... into (ppd-mark.c), each with DuplexNoTumble for the long edge and
    // DuplexTumble for the short one, and "sides" itself, which a queue with no driver lists under the job's own names.
    private static readonly HashSet<string> Driver = new(StringComparer.Ordinal) { "Duplex", "EFDuplex", "EFDuplexing", "KD03Duplex", "JCLDuplex" };
    private const string Ipp = "sides";

    internal static bool IsSides(string key) => key == Ipp || Driver.Contains(key);

    /// <summary>Null when the option is not about sides. Choices are as lpoptions gives them, the one in use starred.</summary>
    internal static (bool TwoSided, PrinterSide? InUse)? Read(string key, IReadOnlyList<string> choices)
    {
        if (!IsSides(key)) return null;
        (string Long, string Short) names = key == Ipp ? ("two-sided-long-edge", "two-sided-short-edge") : ("DuplexNoTumble", "DuplexTumble");
        bool twoSided = choices.Any(c => c.TrimStart('*') == names.Long);
        string? starred = choices.FirstOrDefault(c => c.StartsWith('*'))?[1..];
        PrinterSide? inUse = starred == null ? null : starred == names.Long ? PrinterSide.Long : starred == names.Short ? PrinterSide.Short : PrinterSide.One;
        return (twoSided, inUse);
    }
}
