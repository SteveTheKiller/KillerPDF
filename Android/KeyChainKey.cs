using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Android.App;
using Android.Security;
using KillerPDF.Screens;

namespace KillerPDF.Phone
{
    /// <summary>Signs with a certificate the phone keeps. Android asks the person which one, and whether the
    /// app may use it; the private key never leaves the phone's keystore, so each signature is made there.</summary>
    internal static class KeyChainKey
    {
        internal static async Task<SigningKey?> Choose(Activity activity)
        {
            var chosen = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
            KeyChain.ChoosePrivateKeyAlias(activity, new Chosen(chosen), null, null, null, -1, null);
            if (await chosen.Task is not { } alias) return null;
            // Android refuses these two on the main thread.
            return await Task.Run(() =>
            {
                var key = KeyChain.GetPrivateKey(activity, alias) ?? throw new CryptographicException("Android gave no key for " + alias + ".");
                var chain = KeyChain.GetCertificateChain(activity, alias) ?? throw new CryptographicException("Android gave no certificate for " + alias + ".");
                var certificates = chain.Select(c => X509CertificateLoader.LoadCertificate(c.GetEncoded()!)).ToArray();
                var holder = certificates[0];
                AsymmetricAlgorithm signer = key.Algorithm switch
                {
                    "RSA" => new KeystoreRsa(key, holder.GetRSAPublicKey()!),
                    "EC" => new KeystoreEcdsa(key, holder.GetECDsaPublicKey()!),
                    _ => throw new CryptographicException("A " + key.Algorithm + " key can't sign a PDF."),
                };
                return new SigningKey(holder, certificates[1..], signer);
            });
        }

        private sealed class Chosen(TaskCompletionSource<string?> chosen) : Java.Lang.Object, IKeyChainAliasCallback
        {
            public void Alias(string? alias) => chosen.TrySetResult(alias);
        }

        private static byte[] Sign(Java.Security.IPrivateKey key, string algorithm, byte[] data)
        {
            var signature = Java.Security.Signature.GetInstance(algorithm)!;
            signature.InitSign(key);
            signature.Update(data);
            return signature.Sign()!;
        }

        // The keystore signs the hash it is given as it is, so the hash goes in wrapped the way PKCS #1 wants.
        private sealed class KeystoreRsa(Java.Security.IPrivateKey key, RSA publicKey) : RSA
        {
            public override int KeySize { get => publicKey.KeySize; set => throw new NotSupportedException(); }
            public override KeySizes[] LegalKeySizes => publicKey.LegalKeySizes;
            public override RSAParameters ExportParameters(bool includePrivateParameters) =>
                includePrivateParameters ? throw new CryptographicException("The key stays in the phone.") : publicKey.ExportParameters(false);
            public override void ImportParameters(RSAParameters parameters) => throw new NotSupportedException();

            public override byte[] SignHash(byte[] hash, HashAlgorithmName hashAlgorithm, RSASignaturePadding padding)
            {
                if (padding != RSASignaturePadding.Pkcs1) throw new CryptographicException("Only PKCS #1 signatures are made with this key.");
                string oid = hashAlgorithm.Name switch
                {
                    "SHA256" => "2.16.840.1.101.3.4.2.1",
                    "SHA384" => "2.16.840.1.101.3.4.2.2",
                    "SHA512" => "2.16.840.1.101.3.4.2.3",
                    _ => throw new CryptographicException("Unexpected hash " + hashAlgorithm.Name + "."),
                };
                var info = new AsnWriter(AsnEncodingRules.DER);
                info.PushSequence();
                info.PushSequence();
                info.WriteObjectIdentifier(oid);
                info.WriteNull();
                info.PopSequence();
                info.WriteOctetString(hash);
                info.PopSequence();
                return Sign(key, "NONEwithRSA", info.Encode());
            }

            public override bool VerifyHash(byte[] hash, byte[] signature, HashAlgorithmName hashAlgorithm, RSASignaturePadding padding) =>
                publicKey.VerifyHash(hash, signature, hashAlgorithm, padding);

            protected override void Dispose(bool disposing)
            {
                if (disposing) publicKey.Dispose();
                base.Dispose(disposing);
            }
        }

        // The keystore gives the DER form; .NET wants the two numbers side by side.
        private sealed class KeystoreEcdsa(Java.Security.IPrivateKey key, ECDsa publicKey) : ECDsa
        {
            public override int KeySize { get => publicKey.KeySize; set => throw new NotSupportedException(); }
            public override KeySizes[] LegalKeySizes => publicKey.LegalKeySizes;
            public override ECParameters ExportParameters(bool includePrivateParameters) =>
                includePrivateParameters ? throw new CryptographicException("The key stays in the phone.") : publicKey.ExportParameters(false);

            public override byte[] SignHash(byte[] hash)
            {
                byte[] der = Sign(key, "NONEwithECDSA", hash);
                int half = (KeySize + 7) / 8;
                var reader = new AsnReader(der, AsnEncodingRules.DER).ReadSequence();
                var both = new byte[half * 2];
                Put(reader.ReadIntegerBytes().Span, both.AsSpan(0, half));
                Put(reader.ReadIntegerBytes().Span, both.AsSpan(half, half));
                return both;
            }

            private static void Put(ReadOnlySpan<byte> number, Span<byte> into)
            {
                number = number.TrimStart((byte)0);
                number.CopyTo(into[(into.Length - number.Length)..]);
            }

            public override bool VerifyHash(byte[] hash, byte[] signature) => publicKey.VerifyHash(hash, signature);

            protected override void Dispose(bool disposing)
            {
                if (disposing) publicKey.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
