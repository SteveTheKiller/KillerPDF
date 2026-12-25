using System.Buffers.Binary;
using System.Text;
using KillerPdf.Engine.Filters;
using KillerPdf.Engine.Objects;
using Xunit;

namespace KillerPdf.Engine.Tests.Filters;

/// <summary>
/// A few damaged bytes can ask for far more than a picture needs, and the coded data never runs out: the decoder goes on
/// with made up bits. Such a picture was decoded for up to half a minute, or forever.
/// </summary>
public sealed class Jbig2DamagedSizeTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(3);

    [Theory]
    [InlineData(28, "10FFB3B6")] // empty runs in the list of exported symbols
    [InlineData(2, "0A465D463AFF891644C3FFE2EF483274")]
    [InlineData(11, "2EFFCD28E7E6")] // height classes with no symbol in them
    [InlineData(16, "2EFF9FE55F43C03D91F09728C0")]
    [InlineData(5, "8C0E4566")] // 467 million pixels each, all made up after the data ended
    [InlineData(16, "4CA3744A25D9B9207FFD8603")] // the first has 522 million pixels
    public async Task ADictionaryThatNeverEndsIsRefused(int symbols, string coded)
    {
        PdfFilterException refused = await Assert.ThrowsAsync<PdfFilterException>(
            () => Decoded(PageWithText(symbols, Convert.FromHexString(coded), 8, 1)));

        Assert.Contains("symbol dictionary", refused.Message, StringComparison.Ordinal);
    }

    // The rows after the page's last one were decoded and thrown away.
    [Fact]
    public async Task ARegionFarTallerThanItsPageIsAsFastAsOneThatFits()
    {
        byte[] fits = await Decoded(PageWithRegion(8, 8));

        Assert.Contains(fits, row => row != 0xff);
        Assert.Equal(fits, await Decoded(PageWithRegion(8, 1_000_000_000)));
    }

    // The only region of a page and as large as it is the page, wherever a damaged header puts it.
    [Theory]
    [InlineData(5)]
    [InlineData(100)]
    public async Task ARegionAsLargeAsItsPageFillsItFromAnyPlace(int top) =>
        Assert.Equal(await Decoded(PageWithRegion(8, 8)), await Decoded(PageWithRegion(8, 8, top)));

    [Fact]
    public async Task ARegionBelowItsPageLeavesThePageEmpty() =>
        Assert.All(await Decoded(PageWithRegion(8, 4, 100)), row => Assert.Equal(0xff, row));

    // Each row needs the whole one before it, so a region can't be cut at the side.
    [Fact]
    public async Task ARegionFarWiderThanItsPageIsRefused()
    {
        PdfFilterException refused = await Assert.ThrowsAsync<PdfFilterException>(() => Decoded(PageWithRegion(200_000_000, 8)));

        Assert.Contains("larger than a picture can use", refused.Message, StringComparison.Ordinal);
    }

    private static Task<byte[]> Decoded(byte[] picture) => Task.Run(() => PdfStreamDecoder.Decode(new PdfStream(new PdfDictionary(
        [new(new PdfName(Encoding.ASCII.GetBytes("Filter")), new PdfName(Encoding.ASCII.GetBytes("JBIG2Decode")))]), picture))).WaitAsync(Patience);

    /// <summary>A page of 8 by 8 pixels, a symbol dictionary with this coded data, and a text region that uses it.</summary>
    private static byte[] PageWithText(int symbols, byte[] coded, int height, int letters) => Page(
        (0, [], [0, 0, 3, 0xff, 0xfd, 0xff, 2, 0xfe, 0xfe, 0xfe, .. Numbers(symbols, symbols), .. coded]),
        (6, [1], [.. Numbers(8, height, 0, 0), 0, 0, 0x10, .. Numbers(letters), 0, 0, 0, 0]));

    /// <summary>A page of 8 by 8 pixels with a coded region of this size, this far down.</summary>
    private static byte[] PageWithRegion(int width, int height, int top = 0) => Page(
        (38, [], [.. Numbers(width, height, 0, top), 0, 0, 3, 0xff, 0xfd, 0xff, 2, 0xfe, 0xfe, 0xfe, 0x12, 0x34, 0x56, 0x78, 0x9a]));

    private static byte[] Page(params (byte Type, byte[] References, byte[] Data)[] segments)
    {
        List<byte> file = [];
        (byte, byte[], byte[]) page = (48, [], [.. Numbers(8, 8, 0, 0), 0, 0, 0]);
        int number = 0;
        foreach (var (type, references, data) in segments.Prepend(page))
            file.AddRange([.. Numbers(number++), type, (byte)(references.Length << 5), .. references, 1, .. Numbers(data.Length), .. data]);
        return [.. file];
    }

    private static byte[] Numbers(params int[] values)
    {
        byte[] bytes = new byte[values.Length * 4];
        for (int index = 0; index < values.Length; index++) BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(index * 4), values[index]);
        return bytes;
    }
}
