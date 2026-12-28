using System;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace KillerPDF.Tests;

/// <summary>Looks for a word in a finished file the way somebody with another program could.</summary>
internal static class FileContent
{
    /// <summary>The word in the raw bytes or in any stream that unpacks, in one and two byte letters or in hex.</summary>
    internal static bool Holds(byte[] file, string word)
    {
        byte[] wide = Encoding.BigEndianUnicode.GetBytes(word);
        byte[][] forms = [Encoding.Latin1.GetBytes(word), wide, Encoding.ASCII.GetBytes(Convert.ToHexString(wide)),
            Encoding.ASCII.GetBytes(Convert.ToHexString(Encoding.Latin1.GetBytes(word)))];
        if (In(file)) return true;
        for (int at = 0; ;)
        {
            int next = file.AsSpan(at).IndexOf("stream"u8);
            if (next < 0) return false;
            at += next + "stream".Length;
            int start = at;
            while (start < file.Length && file[start] is (byte)'\r' or (byte)'\n') start++;
            using var plain = new MemoryStream();
            try
            {
                using var packed = new ZLibStream(new MemoryStream(file, start, file.Length - start), CompressionMode.Decompress);
                packed.CopyTo(plain);
            }
            catch (InvalidDataException)
            {
                // Not a packed stream, or its end; what came out before that is searched.
            }
            if (In(plain.ToArray())) return true;
        }

        bool In(byte[] data) => Array.Exists(forms, form => data.AsSpan().IndexOf(form) >= 0);
    }
}
