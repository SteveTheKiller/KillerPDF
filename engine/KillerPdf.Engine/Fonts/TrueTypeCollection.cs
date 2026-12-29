using System.Buffers.Binary;

namespace KillerPdf.Engine.Fonts;

/// <summary>
/// A .ttc is one file holding several faces that share table data: a 'ttcf' header, then one offset table per face, whose
/// directory entries point at tables anywhere in the file. A face is taken out by copying its tables into a font file of its
/// own with rewritten offsets. No glyph data is touched or re-encoded.
/// </summary>
public static class TrueTypeCollection
{
    /// <summary>The number of faces in a collection, or 0 for a file that isn't one.</summary>
    public static int FaceCount(ReadOnlySpan<byte> font) =>
        font.Length >= 12 && font[..4].SequenceEqual("ttcf"u8) ? (int)Math.Min(BinaryPrimitives.ReadUInt32BigEndian(font[8..]), 1024) : 0;

    /// <summary>Rebuilds one face of a collection as a font file of its own. Null when the collection is damaged or has no
    /// such face, which sends the caller back to its own fallback.</summary>
    public static byte[]? Face(ReadOnlySpan<byte> collection, int index)
    {
        // ttcf header: tag(4) version(4) numFonts(4), then an offset(4) for each font
        if (index < 0 || index >= FaceCount(collection) || 16L + index * 4L > collection.Length) return null;
        uint directory = BinaryPrimitives.ReadUInt32BigEndian(collection[(12 + index * 4)..]);
        if (directory > collection.Length - 12) return null;
        ReadOnlySpan<byte> face = collection[(int)directory..];
        int tables = BinaryPrimitives.ReadUInt16BigEndian(face[4..]), header = 12 + tables * 16;
        if (tables is < 1 or > 512 || header > face.Length) return null;

        // The new file: a 12-byte header, the directory, then each table padded to a 4-byte boundary, which the format
        // requires and the table checksums assume.
        long total = header;
        for (int table = 0; table < tables; table++)
        {
            ReadOnlySpan<byte> entry = face[(12 + table * 16)..];
            uint offset = BinaryPrimitives.ReadUInt32BigEndian(entry[8..]), length = BinaryPrimitives.ReadUInt32BigEndian(entry[12..]);
            if ((long)offset + length > collection.Length) return null;
            total += (length + 3L) & ~3L;
        }
        if (total > int.MaxValue) return null;

        var result = new byte[total];
        // The header and the directory as they are, with checksums that still stand. Only the offsets change.
        face[..header].CopyTo(result);
        // Search range, entry selector and range shift follow from the number of tables, and some readers use them.
        int power = 1, selector = 0;
        while (power * 2 <= tables) { power *= 2; selector++; }
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(6), (ushort)(power * 16));
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(8), (ushort)selector);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(10), (ushort)(tables * 16 - power * 16));
        int write = header;
        for (int table = 0; table < tables; table++)
        {
            int entry = 12 + table * 16;
            int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(face[(entry + 8)..]), length = (int)BinaryPrimitives.ReadUInt32BigEndian(face[(entry + 12)..]);
            collection.Slice(offset, length).CopyTo(result.AsSpan(write));
            BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(entry + 8), (uint)write);
            write += (length + 3) & ~3;   // the bytes in between stay zero
        }
        return result;
    }
}
