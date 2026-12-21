// Checks a release's SHA256SUMS.txt against its detached signature, SHA256SUMS.txt.sig, made with the Killer Tools package
// key, the same key that signs packages.killertools.net. An AppImage swaps itself only for a file whose checksum a signed
// list carries, so a release asset and checksum list changed together are refused. .NET has no Ed25519, so the check is
// done here (RFC 8032). It reads only what gpg makes with that key: one version 4 signature packet over binary data, EdDSA
// with SHA-512. Anything else is not a signature.
using System.Numerics;
using System.Security.Cryptography;

namespace KillerPDF.Services
{
    internal static class ReleaseSignature
    {
        /// <summary>The Ed25519 public key of "Killer Tools Packages", fingerprint 4E56 189F B92F 45E2 0947 7D24 34EB 0942
        /// 6BAF 83A0, as packages.killertools.net publishes it in killertools.gpg.</summary>
        internal static readonly byte[] PackageKey = Convert.FromHexString("3EE9CA6445D064AC52936E2123567180A2738EEA11DF0A3AAD7C8D210CFAA9C9");

        /// <summary>True when <paramref name="signature"/> is the package key's (or <paramref name="publicKey"/>'s)
        /// signature over exactly <paramref name="data"/>.</summary>
        internal static bool Verify(byte[] data, byte[] signature, byte[]? publicKey = null)
        {
            try { return Check(data, signature, publicKey ?? PackageKey); }
            catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException or OverflowException) { return false; }
        }

        private static bool Check(byte[] data, byte[] sig, byte[] key)
        {
            int at = 0, tag, length;
            byte head = sig[at++];
            if ((head & 0x80) == 0) return false;
            if ((head & 0x40) != 0)
            {
                tag = head & 0x3F;
                int first = sig[at++];
                if (first < 192) length = first;
                else if (first < 224) length = ((first - 192) << 8) + sig[at++] + 192;
                else if (first == 255) { length = (sig[at] << 24) | (sig[at + 1] << 16) | (sig[at + 2] << 8) | sig[at + 3]; at += 4; }
                else return false;
            }
            else
            {
                tag = (head >> 2) & 0x0F;
                switch (head & 3)
                {
                    case 0: length = sig[at++]; break;
                    case 1: length = (sig[at] << 8) | sig[at + 1]; at += 2; break;
                    case 2: length = (sig[at] << 24) | (sig[at + 1] << 16) | (sig[at + 2] << 8) | sig[at + 3]; at += 4; break;
                    default: return false;
                }
            }
            // One signature packet and nothing after it.
            if (tag != 2 || length < 10 || at + length != sig.Length) return false;
            int start = at;
            // Version 4, a signature of binary data, EdDSA, SHA-512.
            if (sig[at] != 4 || sig[at + 1] != 0x00 || sig[at + 2] != 22 || sig[at + 3] != 10) return false;
            int hashedEnd = at + 6 + ((sig[at + 4] << 8) | sig[at + 5]);
            int p = hashedEnd + 2 + ((sig[hashedEnd] << 8) | sig[hashedEnd + 1]);
            byte left0 = sig[p], left1 = sig[p + 1];
            p += 2;
            byte[] r = Mpi(sig, ref p), s = Mpi(sig, ref p);
            if (p != sig.Length) return false;

            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
            hash.AppendData(data);
            hash.AppendData(sig, start, hashedEnd - start);
            int hashed = hashedEnd - start;
            hash.AppendData([4, 0xFF, (byte)(hashed >> 24), (byte)(hashed >> 16), (byte)(hashed >> 8), (byte)hashed]);
            byte[] digest = hash.GetHashAndReset();
            if (digest[0] != left0 || digest[1] != left1) return false;
            return Ed25519.Verify(key, digest, [.. r, .. s]);
        }

        /// <summary>An OpenPGP number, as the 32 bytes Ed25519 keeps it in (big-endian, zeros in front).</summary>
        private static byte[] Mpi(byte[] sig, ref int p)
        {
            int bits = (sig[p] << 8) | sig[p + 1], bytes = (bits + 7) / 8;
            p += 2;
            if (bytes > 32) throw new ArgumentException("too long");
            var value = new byte[32];
            Array.Copy(sig, p, value, 32 - bytes, bytes);
            p += bytes;
            return value;
        }
    }

    /// <summary>Ed25519 signature checking (RFC 8032, section 5.1.7), on public data only, so plain arithmetic is enough.</summary>
    internal static class Ed25519
    {
        private static readonly BigInteger P = BigInteger.Pow(2, 255) - 19;
        private static readonly BigInteger L = BigInteger.Pow(2, 252) + BigInteger.Parse("27742317777372353535851937790883648493");
        private static readonly BigInteger D = Mod(-121665 * Inverse(121666));
        private static readonly BigInteger SqrtMinusOne = BigInteger.ModPow(2, (P - 1) / 4, P);
        private static readonly Point Base = Decode(Convert.FromHexString("5866666666666666666666666666666666666666666666666666666666666666"))!.Value;

        private readonly record struct Point(BigInteger X, BigInteger Y, BigInteger Z, BigInteger T);

        /// <summary>True when <paramref name="signature"/> (R then S, 64 bytes) is <paramref name="publicKey"/>'s
        /// signature over <paramref name="message"/>.</summary>
        internal static bool Verify(byte[] publicKey, byte[] message, byte[] signature)
        {
            if (publicKey.Length != 32 || signature.Length != 64) return false;
            if (Decode(publicKey) is not { } a || Decode(signature[..32]) is not { } r) return false;
            var s = new BigInteger(signature.AsSpan(32), isUnsigned: true);
            if (s >= L) return false;
            byte[] k = SHA512.HashData([.. signature[..32], .. publicKey, .. message]);
            var h = new BigInteger(k, isUnsigned: true) % L;
            return Same(Times(Base, s), Add(r, Times(a, h)));
        }

        private static BigInteger Mod(BigInteger x) { var r = x % P; return r.Sign < 0 ? r + P : r; }
        private static BigInteger Inverse(BigInteger x) => BigInteger.ModPow(Mod(x), P - 2, P);

        private static Point Add(Point a, Point b)
        {
            BigInteger e1 = Mod((a.Y - a.X) * (b.Y - b.X)), e2 = Mod((a.Y + a.X) * (b.Y + b.X));
            BigInteger c = Mod(2 * D * a.T * b.T), d = Mod(2 * a.Z * b.Z);
            BigInteger e = e2 - e1, f = d - c, g = d + c, h = e2 + e1;
            return new Point(Mod(e * f), Mod(g * h), Mod(f * g), Mod(e * h));
        }

        private static Point Times(Point point, BigInteger scalar)
        {
            var result = new Point(0, 1, 1, 0);
            while (scalar > 0)
            {
                if (!scalar.IsEven) result = Add(result, point);
                point = Add(point, point);
                scalar >>= 1;
            }
            return result;
        }

        private static bool Same(Point a, Point b) => Mod(a.X * b.Z - b.X * a.Z) == 0 && Mod(a.Y * b.Z - b.Y * a.Z) == 0;

        private static Point? Decode(byte[] bytes)
        {
            byte[] copy = (byte[])bytes.Clone();
            int sign = copy[31] >> 7;
            copy[31] &= 0x7F;
            var y = new BigInteger(copy, isUnsigned: true);
            if (y >= P) return null;
            BigInteger u = Mod(y * y - 1), v = Mod(D * y * y + 1);
            BigInteger x = Mod(u * BigInteger.ModPow(v, 3, P) * BigInteger.ModPow(Mod(u * BigInteger.ModPow(v, 7, P)), (P - 5) / 8, P));
            BigInteger vx2 = Mod(v * x * x);
            if (vx2 == Mod(-u)) x = Mod(x * SqrtMinusOne);
            else if (vx2 != u) return null;
            if (x == 0 && sign == 1) return null;
            if ((int)(x % 2) != sign) x = P - x;
            return new Point(x, y, 1, Mod(x * y));
        }
    }
}
