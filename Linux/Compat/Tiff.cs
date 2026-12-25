// Reads TIFF, the format scanners make, which Skia does not know. The engine's own stream filters undo the compression.
using System.Buffers.Binary;
using KillerPdf.Engine.Filters;
using KillerPdf.Engine.Objects;
using SkiaSharp;

namespace KillerFamily.Compat;

/// <summary>Pages of 1 to 16 bits in gray, palette, RGB or CMYK, in strips or tiles, stored plain or with any of the fax, LZW, ZIP,
/// PackBits and JPEG compressions.</summary>
internal sealed class TiffFile : PictureFrames
{
    private readonly byte[] _file;
    private readonly bool _little;
    private readonly List<Dictionary<int, (int Type, int Count, int At)>> _pages = [];
    private readonly List<PictureFrame> _frames = [];

    internal static bool Is(ReadOnlySpan<byte> file) => file.Length > 8 && (file.StartsWith("II*\0"u8) || file.StartsWith("MM\0*"u8));
    internal static (double X, double Y) ResolutionOf(byte[] notes) { var read = new TiffFile(notes, sizes: false); return read.Resolution(0); }

    internal TiffFile(byte[] file) : this(file, sizes: true) { }
    private TiffFile(byte[] file, bool sizes)
    {
        _file = file; _little = file[0] == 'I';
        var seen = new HashSet<long>();
        for (long at = U32(4); at != 0 && at + 2 <= file.Length && seen.Add(at);)   // a page list that loops back ends there
        {
            int count = U16(at);
            if (at + 2 + count * 12L > file.Length) break;
            var tags = new Dictionary<int, (int, int, int)>();
            for (int i = 0; i < count; i++)
            {
                long entry = at + 2 + i * 12;
                int type = U16(entry + 2); long values = U32(entry + 4), bytes = values * Size(type);
                long from = bytes <= 4 ? entry + 8 : U32(entry + 8);
                if (bytes > 0 && from + bytes <= file.Length) tags[U16(entry)] = (type, (int)values, (int)from);
            }
            _pages.Add(tags);
            long next = at + 2 + count * 12L;
            at = next + 4 <= file.Length ? U32(next) : 0;
        }
        if (_pages.Count == 0) throw new ArgumentException("This TIFF file has no pages.");
        if (!sizes) return;
        for (int page = 0; page < _pages.Count; page++)
        {
            int width = Int(page, 256, 0), height = Int(page, 257, 0);
            if (width <= 0 || height <= 0 || (long)width * height * 4 > Array.MaxLength) throw new ArgumentException("This TIFF page has no usable size.");
            // A header a few bytes long can claim a page of billions of pixels; one past any real scan is refused before it is made.
            if ((long)width * height > MaximumPixels) throw new ArgumentException("This TIFF page is too large to open.");
            var (x, y) = Resolution(page);
            _frames.Add(new(width, height, x, y));
        }
    }

    private const long MaximumPixels = 256_000_000;   // a little under a 1200 dpi scan of an A3 sheet

    internal override int Count => _pages.Count;
    internal override PictureFrame this[int index] => _frames[index];

    private static int Size(int type) => type switch { 1 or 2 or 6 or 7 => 1, 3 or 8 => 2, 4 or 9 or 11 => 4, 5 or 10 or 12 => 8, _ => 0 };
    private int U16(long at) => _little ? BinaryPrimitives.ReadUInt16LittleEndian(_file.AsSpan((int)at)) : BinaryPrimitives.ReadUInt16BigEndian(_file.AsSpan((int)at));
    private long U32(long at) => _little ? BinaryPrimitives.ReadUInt32LittleEndian(_file.AsSpan((int)at)) : BinaryPrimitives.ReadUInt32BigEndian(_file.AsSpan((int)at));
    private long[] Numbers(int page, int tag) => _pages[page].TryGetValue(tag, out var e)
        ? [.. Enumerable.Range(0, e.Count).Select(i => Size(e.Type) switch { 1 => _file[e.At + i], 2 => U16(e.At + i * 2), _ => U32(e.At + i * Size(e.Type)) })] : [];
    private int Int(int page, int tag, int without) => Numbers(page, tag) is [var first, ..] ? checked((int)first) : without;
    private (double X, double Y) Resolution(int page)
    {
        double Ratio(int tag) => _pages[page].TryGetValue(tag, out var e) && e.Type == 5 && U32(e.At + 4) is > 0 and var under ? (double)U32(e.At) / under : 0;
        double unit = Int(page, 296, 2) switch { 2 => 1, 3 => 2.54, _ => 0 }, x = Ratio(282) * unit, y = Ratio(283) * unit;
        return x > 0 && y > 0 ? (x, y) : default;
    }

    internal override byte[] Decode(int page)
    {
        int width = _frames[page].Width, height = _frames[page].Height;
        int samples = Int(page, 277, 1), bits = Int(page, 258, 1), compression = Int(page, 259, 1), photometric = Int(page, 262, 0);
        bool separate = Int(page, 284, 1) == 2 && samples > 1, tiled = _pages[page].ContainsKey(322);
        if (bits is not (1 or 2 or 4 or 8 or 16) || samples is < 1 or > 16 || Int(page, 339, 1) == 3) throw Unknown($"{bits}-bit samples");
        // Scanners often write the largest RowsPerStrip there is (2^32 - 1) to mean the whole page is one strip.
        int across = tiled ? Int(page, 322, 0) : width, down = tiled ? Int(page, 323, 0)
            : Numbers(page, 278) is [var strip, ..] && strip > 0 ? (int)Math.Min(height, strip) : height;
        long[] starts = Numbers(page, tiled ? 324 : 273), lengths = Numbers(page, tiled ? 325 : 279);
        if (across <= 0 || down <= 0 || starts.Length == 0 || starts.Length != lengths.Length) throw new ArgumentException("This TIFF page has no picture data.");
        int perRow = (width + across - 1) / across, perPlane = perRow * ((height + down - 1) / down);
        int planes = separate ? samples : 1, held = separate ? 1 : samples;
        if (separate && starts.Length < (long)perPlane * planes) throw new ArgumentException("This TIFF page is missing some of its picture data.");
        if (compression == 1)
        {
            // Plain samples take exactly their size, so a page whose strips hold less than its rows need is cut short; it is refused
            // before the page is made, instead of a few bytes growing into gigabytes of padding.
            long need = 0, have = 0, stripe = (across * (long)held * bits + 7) / 8;
            for (int block = 0; block < Math.Min(perPlane, starts.Length / planes); block++)
                need += stripe * (tiled ? down : Math.Min(down, height - block / perRow * down)) * planes;
            foreach (long length in lengths) have += Math.Max(0, length);
            if (have < need) throw new ArgumentException("This TIFF file was cut short.");
        }
        // A JPEG brings its own colors, and most programs store them as brightness and two differences (6).
        if (compression == 7 && photometric is not (0 or 1 or 2 or 5 or 6)) throw Unknown($"color kind {photometric}");
        byte[] pixels = new byte[checked(width * height * 4)];
        var colors = compression == 7 ? null : new Colors(this, page, photometric, bits, samples);
        // One plane at a time would need the whole page at once, so the planes of a block are read together.
        for (int block = 0; block < Math.Min(perPlane, starts.Length / planes); block++)
        {
            int left = block % perRow * across, top = block / perRow * down;
            int rows = tiled ? down : Math.Min(down, height - top), stride = checked((across * held * bits + 7) / 8);
            var parts = new byte[planes][];
            for (int plane = 0; plane < planes; plane++)
            {
                long from = starts[block + plane * perPlane], length = lengths[block + plane * perPlane];
                if (from < 0 || from + length > _file.Length) throw new ArgumentException("This TIFF file was cut short.");
                var data = _file.AsSpan((int)from, (int)length);
                if (compression == 7)
                {
                    Jpeg(page, data, photometric, pixels, width, height, left, top);
                    continue;
                }
                parts[plane] = Unpack(page, data, compression, across, rows, checked(stride * rows));
                if (Int(page, 317, 1) is var predictor and not 1) Unpredict(parts[plane], predictor, across, rows, held, bits, stride);
            }
            if (colors is null) continue;
            for (int y = 0; y < Math.Min(rows, height - top); y++)
                for (int x = 0; x < Math.Min(across, width - left); x++)
                    colors.Write(parts, y * stride, separate ? x : x * samples, separate, pixels.AsSpan(((top + y) * width + left + x) * 4, 4));
        }
        return pixels;
    }

    private static NotSupportedException Unknown(string what) => new($"This TIFF file uses {what}, which cannot be read.");

    private byte[] Unpack(int page, ReadOnlySpan<byte> data, int compression, int across, int rows, int size)
    {
        if (Int(page, 266, 1) == 2)   // the bits of each byte run the other way
        {
            byte[] turned = data.ToArray();
            for (int i = 0; i < turned.Length; i++) turned[i] = (byte)(((turned[i] * 0x80200802UL) & 0x0884422110UL) * 0x0101010101UL >> 32);
            data = turned;
        }
        byte[] plain = compression switch
        {
            1 => data.ToArray(),
            2 => Filter("CCITTFaxDecode", data, ("K", 0), ("Columns", across), ("Rows", rows), ("BlackIs1", true), ("EncodedByteAlign", true), ("EndOfBlock", false)),
            // Fill bits (4 in the options) make each end of line end on a byte, not each row begin on one. The filter skips them.
            3 => Filter("CCITTFaxDecode", data, ("K", (Int(page, 292, 0) & 1) != 0 ? 1 : 0), ("Columns", across), ("Rows", rows), ("BlackIs1", true), ("EndOfBlock", false)),
            4 => Filter("CCITTFaxDecode", data, ("K", -1), ("Columns", across), ("Rows", rows), ("BlackIs1", true), ("EndOfBlock", false)),
            5 => Filter("LZWDecode", data),
            8 or 32946 => Filter("FlateDecode", data),
            32773 => Filter("RunLengthDecode", [.. data, 128]),   // PackBits has no end mark of its own
            _ => throw Unknown($"compression {compression}"),
        };
        if (plain.Length < size) Array.Resize(ref plain, size);   // a short last strip stays white or black, as the rest of the page is kept
        return plain;
    }
    private static byte[] Filter(string name, ReadOnlySpan<byte> data, params (string Name, object Value)[] settings)
    {
        static PdfName Name(string text) => new(System.Text.Encoding.ASCII.GetBytes(text));
        var entries = new List<KeyValuePair<PdfName, PdfObject>> { new(Name("Filter"), Name(name)) };
        if (settings.Length > 0)
            entries.Add(new(Name("DecodeParms"), new PdfDictionary(settings.Select(s => new KeyValuePair<PdfName, PdfObject>(Name(s.Name), s.Value is bool yes ? new PdfBoolean(yes) : new PdfInteger((int)s.Value))))));
        return PdfStreamDecoder.DecodeWithCompatibilityRecovery(new PdfStream(new PdfDictionary(entries), data));
    }
    private void Unpredict(byte[] data, int predictor, int across, int rows, int held, int bits, int stride)
    {
        if (predictor != 2 || bits is not (8 or 16)) throw Unknown($"predictor {predictor} with {bits}-bit samples");
        for (int y = 0; y < rows; y++)
        {
            var row = data.AsSpan(y * stride, stride);
            if (bits == 8) { for (int i = held; i < row.Length; i++) row[i] += row[i - held]; continue; }
            for (int i = held * 2; i + 1 < row.Length; i += 2)
                if (_little) BinaryPrimitives.WriteUInt16LittleEndian(row[i..], (ushort)(BinaryPrimitives.ReadUInt16LittleEndian(row[i..]) + BinaryPrimitives.ReadUInt16LittleEndian(row[(i - held * 2)..])));
                else BinaryPrimitives.WriteUInt16BigEndian(row[i..], (ushort)(BinaryPrimitives.ReadUInt16BigEndian(row[i..]) + BinaryPrimitives.ReadUInt16BigEndian(row[(i - held * 2)..])));
        }
    }

    /// <summary>Each block is a JPEG of its own that shares the page's tables.</summary>
    private void Jpeg(int page, ReadOnlySpan<byte> block, int photometric, byte[] pixels, int width, int height, int left, int top)
    {
        ReadOnlySpan<byte> tables = _pages[page].TryGetValue(347, out var e) ? _file.AsSpan(e.At, e.Count) : default;
        // Three colors with no note are taken for YCbCr; this note says they are RGB.
        ReadOnlySpan<byte> rgb = photometric == 2 ? [0xFF, 0xEE, 0, 14, (byte)'A', (byte)'d', (byte)'o', (byte)'b', (byte)'e', 0, 100, 0, 0, 0, 0, 0] : default;
        byte[] whole = [0xFF, 0xD8, .. rgb, .. tables.Length > 4 ? tables[2..^2] : default, .. block[2..]];
        using var picture = SKBitmap.Decode(whole) ?? throw new ArgumentException("A part of this TIFF page cannot be read.");
        using var bgra = picture.Copy(SKColorType.Bgra8888);
        for (int y = 0; y < Math.Min(bgra.Height, height - top); y++)
            bgra.GetPixelSpan().Slice(y * bgra.RowBytes, Math.Min(bgra.Width, width - left) * 4).CopyTo(pixels.AsSpan(((top + y) * width + left) * 4));
    }

    /// <summary>Turns one pixel's samples into BGRA.</summary>
    private sealed class Colors
    {
        private readonly TiffFile _of;
        private readonly int _kind, _bits, _samples, _alpha;
        private readonly bool _multiplied;
        private readonly long[] _palette;
        internal Colors(TiffFile of, int page, int kind, int bits, int samples)
        {
            (_of, _kind, _bits, _samples, _palette) = (of, kind, bits, samples, of.Numbers(page, 320));
            int needed = kind switch { 0 or 1 => 1, 2 => 3, 3 => 1, 5 => 4, _ => throw Unknown($"color kind {kind}") };
            if (samples < needed || (kind == 3 && _palette.Length < 3 << bits)) throw new ArgumentException("This TIFF page is missing its colors.");
            int extra = samples > needed ? of.Int(page, 338, 0) : 0;
            _alpha = extra is 1 or 2 ? needed : -1; _multiplied = extra == 1;
        }
        private int Raw(byte[] data, int row, int index) => _bits switch
        {
            8 => data[row + index],
            16 => data[row + index * 2 + (_of._little ? 1 : 0)],   // the high byte is all a screen shows
            _ => data[row + index * _bits / 8] >> (8 - _bits - index * _bits % 8) & ((1 << _bits) - 1),
        };
        internal void Write(byte[][] parts, int row, int index, bool separate, Span<byte> to)
        {
            int Raw(int sample) => separate ? this.Raw(parts[sample], row, index) : this.Raw(parts[0], row, index + sample);
            int Level(int sample) => _bits >= 8 ? Raw(sample) : Raw(sample) * 255 / ((1 << _bits) - 1);
            to[3] = 255;
            switch (_kind)
            {
                case 0: to[0] = to[1] = to[2] = (byte)(255 - Level(0)); break;
                case 1: to[0] = to[1] = to[2] = (byte)Level(0); break;
                case 2: to[2] = (byte)Level(0); to[1] = (byte)Level(1); to[0] = (byte)Level(2); break;
                case 3:
                    // A palette index is a whole number, so a 16-bit one needs both of its bytes, not only the high one a screen level uses.
                    byte[] indices = parts[0];
                    int at = row + index * 2;
                    int color = _bits == 16
                        ? (_of._little ? indices[at] | indices[at + 1] << 8 : indices[at] << 8 | indices[at + 1])
                        : Raw(0), colors = 1 << _bits;
                    to[2] = (byte)(_palette[color] >> 8); to[1] = (byte)(_palette[color + colors] >> 8); to[0] = (byte)(_palette[color + colors * 2] >> 8);
                    break;
                case 5:
                    int light = 255 - Level(3);
                    to[2] = (byte)((255 - Level(0)) * light / 255); to[1] = (byte)((255 - Level(1)) * light / 255); to[0] = (byte)((255 - Level(2)) * light / 255);
                    break;
            }
            if (_alpha < 0) return;
            int alpha = Level(_alpha);
            to[3] = (byte)alpha;
            if (_multiplied && alpha > 0) for (int i = 0; i < 3; i++) to[i] = (byte)Math.Min(255, to[i] * 255 / alpha);
        }
    }
}
