using System.Buffers.Binary;
using System.Text;
using KillerPdf.Engine.Filters;
using KillerPdf.Engine.Objects;
using Xunit;

namespace KillerPdf.Engine.Tests.Filters;

/// <summary>
/// A damaged symbol dictionary can count in steps of nothing: empty runs in its list of exported symbols, or height
/// classes with no symbol in them. Its coded data never runs out, so the picture was decoded forever.
/// </summary>
public sealed class Jbig2EndlessDictionaryTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    [Theory]
    [InlineData(28, "10FFB3B6")] // empty runs
    [InlineData(2, "0A465D463AFF891644C3FFE2EF483274")]
    [InlineData(11, "2EFFCD28E7E6")] // empty height classes
    [InlineData(16, "2EFF9FE55F43C03D91F09728C0")]
    public async Task ADictionaryThatNeverEndsIsRefused(int symbols, string coded)
    {
        var picture = new PdfStream(new PdfDictionary(
            [new(new PdfName(Encoding.ASCII.GetBytes("Filter")), new PdfName(Encoding.ASCII.GetBytes("JBIG2Decode")))]),
            PageWithText(symbols, Convert.FromHexString(coded)));

        Task<byte[]> decoding = Task.Run(() => PdfStreamDecoder.Decode(picture, 1 << 20));

        PdfFilterException refused = await Assert.ThrowsAsync<PdfFilterException>(() => decoding.WaitAsync(Patience));
        Assert.Contains("symbol dictionary", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>A page of 8 by 8 pixels, a symbol dictionary with this coded data, and a text region that uses it.</summary>
    private static byte[] PageWithText(int symbols, byte[] coded)
    {
        List<byte> file = [];

        Segment(0, 48, [], 19);
        Numbers(8, 8, 0, 0);
        file.AddRange(new byte[3]);

        Segment(1, 0, [], 18 + coded.Length);
        file.AddRange([0, 0, 3, 0xff, 0xfd, 0xff, 2, 0xfe, 0xfe, 0xfe]);
        Numbers(symbols, symbols);
        file.AddRange(coded);

        Segment(2, 6, [1], 27);
        Numbers(8, 8, 0, 0);
        file.AddRange([0, 0, 0x10]);
        Numbers(1);
        file.AddRange(new byte[4]);
        return [.. file];

        void Segment(int number, byte type, byte[] references, int length)
        {
            Numbers(number);
            file.Add(type);
            file.Add((byte)(references.Length << 5));
            file.AddRange(references);
            file.Add(1);
            Numbers(length);
        }

        void Numbers(params int[] values)
        {
            Span<byte> bytes = stackalloc byte[4];
            foreach (int value in values)
            {
                BinaryPrimitives.WriteInt32BigEndian(bytes, value);
                file.AddRange(bytes);
            }
        }
    }
}
