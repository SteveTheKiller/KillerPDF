// Derived from Apache PDFBox JBIG2 ImageIO Plugin and its C# port.
// Modified for the KillerPDF engine.

namespace KillerPdf.Engine.Filters.Jbig2
{
    /// <summary>
    /// This segment flags an end of stripe (see JBIG2 ISO standard, 7.4.9).
    /// </summary>
    internal sealed class EndOfStripe : ISegmentData
    {
        private readonly int lineNumber;

        public EndOfStripe(SubInputStream subInputStream)
        {
            lineNumber = (int)(subInputStream.ReadBits(32) & 0xffffffff);
        }

        public int GetLineNumber()
        {
            return lineNumber;
        }
    }
}
