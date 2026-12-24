// Derived from Apache PDFBox JBIG2 ImageIO Plugin and its C# port.
// Modified for the KillerPDF engine.

namespace KillerPdf.Engine.Filters.Jbig2
{
    /// <summary>
    /// Interface for all data parts of segments. Each reads its header when it is made, see
    /// <see cref="SegmentHeader.GetSegmentData"/>.
    /// </summary>
    internal interface ISegmentData
    {
    }
}
