// The personal certificates of a Linux desktop: the NSS store Chrome and LibreOffice use, Firefox's and Thunderbird's own ones, and
// the smart cards and USB tokens known to either. Without the library there are no certificates here, and a certificate file still works.
using System.Formats.Asn1;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using KillerPDF.Controls;

namespace KillerPDF.Services.Signing;

/// <summary>Services/Signing/WindowsCertificateStore.cs for Linux. The name is the one the shared files ask for.</summary>
internal static class WindowsCertificateStore
{
    public static IReadOnlyList<X509Certificate2> ListSigningCertificates() => Nss.Certificates(CanSign);

    /// <summary>The certificates a document can be protected for. Their keys stay where they are.</summary>
    public static IReadOnlyList<X509Certificate2> ListEncryptionCertificates() => Nss.Certificates(PdfEngineIntegration.CanEncryptForRecipient);

    /// <summary>The same ones with their private keys, to open a document protected for one of them. A card keeps its key, so its certificate is left out.</summary>
    public static IReadOnlyList<X509Certificate2> ListDecryptionCertificates() => [.. ListEncryptionCertificates().Select(Nss.WithPrivateKey).OfType<X509Certificate2>()];

    private static bool CanSign(X509Certificate2 cert) =>
        cert.Extensions.OfType<X509KeyUsageExtension>().FirstOrDefault() is not { } use
        || (use.KeyUsages & (X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation)) != 0;
}

/// <summary>A certificate chosen from the store. Asking for it asks for the store's password when it has one.</summary>
internal sealed class StoreCertificateProvider(X509Certificate2 cert) : ICertificateProvider
{
    public string DisplayName => cert.GetNameInfo(X509NameType.SimpleName, forIssuer: false) is { Length: > 0 } name ? name : cert.Subject;
    public X509Certificate2 GetCertificate() => StoreKeys.For(cert) is not null ? cert : throw new CryptographicException("The certificate's private key could not be used.");
}

/// <summary>The key a store certificate signs with. It signs inside the store or the card and is never read out.</summary>
internal static class StoreKeys
{
    private static readonly ConditionalWeakTable<X509Certificate2, AsymmetricAlgorithm> Found = [];

    internal static AsymmetricAlgorithm? For(X509Certificate2 cert)
    {
        if (cert.HasPrivateKey) return null;
        if (Found.TryGetValue(cert, out var known)) return known;
        if (Nss.SigningKey(cert) is not { } key) return null;
        Found.Add(cert, key);
        return key;
    }
}

internal static unsafe partial class Nss
{
    private const string Library = "libnss3.so";
    private static readonly Lock Gate = new();
    private static readonly Dictionary<string, nint> Handles = [];   // the library's own certificates, by thumbprint
    private static bool? _ready;
    private static bool _mayAsk;

    [StructLayout(LayoutKind.Sequential)]
    private struct Item { public int Type; public byte* Data; public uint Length; public readonly ReadOnlySpan<byte> Bytes => new(Data, (int)Length); }

    // SECKEYEncryptedPrivateKeyInfo: the memory it is in, how it is encrypted, and the key.
    [StructLayout(LayoutKind.Sequential)]
    private struct EncryptedKey { public nint Arena; public Item Algorithm, Parameters, Data; }

    internal static IReadOnlyList<X509Certificate2> Certificates(Func<X509Certificate2, bool> wanted)
    {
        lock (Gate)
        {
            if (!Ready()) return [];
            var found = new Dictionary<string, X509Certificate2>();
            const int UserCertificatesOnce = 5;
            const uint AnyMechanism = 0xFFFFFFFF;
            Add(PK11_ListCerts(UserCertificatesOnce, 0));
            // A locked store or card does not say which of its certificates have a key, so all of them are offered.
            nint slots = PK11_GetAllTokens(new(AnyMechanism), 0, 0, 0);
            if (slots != 0)
            {
                for (nint at = *(nint*)slots; at != 0; at = *(nint*)at)   // the next one, the one before, the slot
                    if (((nint*)at)[2] is var slot && PK11_NeedLogin(slot) != 0 && PK11_IsLoggedIn(slot, 0) == 0) Add(PK11_ListCertsInSlot(slot));
                PK11_FreeSlotList(slots);
            }
            return [.. found.Values];

            void Add(nint list)
            {
                if (list == 0) return;
                // A ring of nodes that starts and ends at the list itself: the next one, the one before, the certificate.
                for (nint node = *(nint*)list; node != list; node = *(nint*)node)
                {
                    nint held = ((nint*)node)[2];
                    Item der = default;   // the certificate's own bytes, not a copy
                    if (CERT_GetCertificateDer(held, &der) != 0) continue;
                    X509Certificate2 cert;
                    try { cert = X509CertificateLoader.LoadCertificate(der.Bytes); }
                    catch (CryptographicException) { continue; }
                    if (!wanted(cert) || !found.TryAdd(cert.Thumbprint, cert)) { cert.Dispose(); continue; }
                    if (!Handles.ContainsKey(cert.Thumbprint)) Handles[cert.Thumbprint] = CERT_DupCertificate(held);
                }
                CERT_DestroyCertList(list);
            }
        }
    }

    internal static AsymmetricAlgorithm? SigningKey(X509Certificate2 cert)
    {
        nint key = FindKey(cert);
        if (key == 0) return null;
        if (cert.GetRSAPublicKey() is { } rsa) return new StoreRsa(key, rsa);
        if (cert.GetECDsaPublicKey() is { } ec) return new StoreEcdsa(key, ec);
        SECKEY_DestroyPrivateKey(key);
        return null;
    }

    /// <summary>The certificate with a copy of its private key, or null when the store does not hand the key out.</summary>
    internal static X509Certificate2? WithPrivateKey(X509Certificate2 cert)
    {
        nint key = FindKey(cert);
        if (key == 0) return null;
        // The library hands a key out only encrypted, so it is wrapped with a password made up here and used once.
        byte[] secret = System.Text.Encoding.ASCII.GetBytes(Convert.ToHexString(RandomNumberGenerator.GetBytes(24)));
        try
        {
            lock (Gate)
            {
                fixed (byte* at = secret)
                fixed (byte* aes = (ReadOnlySpan<byte>)[0x60, 0x86, 0x48, 0x01, 0x65, 0x03, 0x04, 0x01, 0x2A])   // AES-256 in CBC mode
                {
                    Item password = new() { Data = at, Length = (uint)secret.Length }, cipher = new() { Data = aes, Length = 9 };
                    nint slot = PK11_GetSlotFromPrivateKey(key);
                    var sealed_ = (EncryptedKey*)PK11_ExportEncryptedPrivKeyInfo(slot, SECOID_FindOIDTag(&cipher), &password, key, 2000, 0);
                    PK11_FreeSlot(slot);
                    if (sealed_ == null) return null;
                    var der = new AsnWriter(AsnEncodingRules.DER);
                    using (der.PushSequence())
                    {
                        using (der.PushSequence())
                        {
                            der.WriteEncodedValue([0x06, (byte)sealed_->Algorithm.Length, .. sealed_->Algorithm.Bytes]);
                            der.WriteEncodedValue(sealed_->Parameters.Bytes);
                        }
                        der.WriteOctetString(sealed_->Data.Bytes);
                    }
                    PORT_FreeArena(sealed_->Arena, 1);
                    using var rsa = RSA.Create();
                    rsa.ImportEncryptedPkcs8PrivateKey(secret, der.Encode(), out _);
                    return cert.CopyWithPrivateKey(rsa);
                }
            }
        }
        catch (Exception bad) when (bad is CryptographicException or AsnContentException or ArgumentException or InvalidOperationException) { return null; }
        finally { SECKEY_DestroyPrivateKey(key); }
    }

    internal static void Forget(nint key) => SECKEY_DestroyPrivateKey(key);

    internal static byte[] Sign(nint key, ReadOnlySpan<byte> hash)
    {
        lock (Gate)
        {
            int length = PK11_SignatureLen(key);
            if (length <= 0) throw new CryptographicException("The certificate store could not sign.");
            byte[] signature = new byte[length];
            fixed (byte* to = signature)
            fixed (byte* from = hash)
            {
                Item made = new() { Data = to, Length = (uint)length }, given = new() { Data = from, Length = (uint)hash.Length };
                if (PK11_Sign(key, &made, &given) != 0) throw new CryptographicException("The certificate store or card refused to sign.");
                return made.Length == length ? signature : signature[..(int)made.Length];
            }
        }
    }

    private static nint FindKey(X509Certificate2 cert)
    {
        lock (Gate)
        {
            if (!Ready() || !Handles.TryGetValue(cert.Thumbprint, out nint held)) return 0;
            _mayAsk = true;
            try { return PK11_FindKeyByAnyCert(held, 0); }
            finally { _mayAsk = false; }
        }
    }

    // The library allows one main store. The others are opened beside it, all of them to read only.
    private static bool Ready()
    {
        if (_ready is { } known) return known;
        try
        {
            const uint ReadOnly = 0x1, NoBuiltInRoots = 0x10;
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string? main = new[] { Path.Combine(home, ".pki", "nssdb"), "/etc/pki/nssdb" }.FirstOrDefault(at => File.Exists(Path.Combine(at, "cert9.db")));
            bool open = main is not null && NSS_Initialize("sql:" + main, "", "", "pkcs11.txt", ReadOnly | NoBuiltInRoots) == 0 || NSS_NoDB_Init(".") == 0;
            if (open)
            {
                PK11_SetPasswordFunc(&AskForPassword);
                foreach (var (program, at) in Profiles(home)) SECMOD_OpenUserDB($"configdir='sql:{at.Replace("'", "\\'")}' tokenDescription='{program}' flags=readOnly");
                // The cards and tokens the desktop knows. Cards set up in one of the stores above are there already.
                SECMOD_LoadUserModule("library=libp11-kit.so.0 name=\"p11-kit\"", 0, 0);
            }
            _ready = open;
        }
        catch (Exception missing) when (missing is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { _ready = false; }
        return _ready.Value;
    }

    private static IEnumerable<(string Program, string At)> Profiles(string home)
    {
        (string, string)[] places =
        [
            ("Firefox", ".mozilla/firefox"), ("Firefox", ".config/mozilla/firefox"), ("Firefox", "snap/firefox/common/.mozilla/firefox"), ("Firefox", ".var/app/org.mozilla.firefox/.mozilla/firefox"),
            ("Thunderbird", ".thunderbird"), ("Thunderbird", "snap/thunderbird/common/.thunderbird"), ("Thunderbird", ".var/app/org.mozilla.Thunderbird/.thunderbird"),
        ];
        foreach (var (program, place) in places)
        {
            string[] inside;
            try { inside = Directory.GetDirectories(Path.Combine(home, place)); }
            catch (Exception unreadable) when (unreadable is IOException or UnauthorizedAccessException) { continue; }
            foreach (string at in inside) if (File.Exists(Path.Combine(at, "cert9.db"))) yield return (program, at);
        }
    }

    // The library frees the answer, so it is made with the library's own allocator. No answer gives up.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static nint AskForPassword(nint slot, int again, nint _)
    {
        try
        {
            if (!_mayAsk) return 0;
            string name = Marshal.PtrToStringUTF8(PK11_GetTokenName(slot))?.Trim() ?? "";
            string? password = Asks is { } ask ? ask(name) : null;
            return password is null ? 0 : PORT_Strdup_Util(password);
        }
        catch (Exception) { return 0; }   // nothing may be thrown through the library
    }

    /// <summary>Asks for the password of a store or the PIN of a card, by its name. The command line asks in the terminal.</summary>
    private static Func<string, string?>? Asks => Application.Current?.MainWindow is { } window
        ? name => Dispatcher.UIThread.Invoke(() =>
        {
            var busy = System.Windows.Input.Mouse.OverrideCursor;
            System.Windows.Input.Mouse.OverrideCursor = null;
            try { return KillerDialog.PromptPassword(Application.Current!.Windows.OfType<Window>().LastOrDefault(w => w.IsActive) ?? window, name,
                LocaleManager.Loc("Str_PasswordProtected"), LocaleManager.Loc("Str_Restricted_Unlock")); }
            finally { System.Windows.Input.Mouse.OverrideCursor = busy; }
        })
        : Console.IsInputRedirected ? null : name =>
        {
            Console.Error.Write(name + ": ");
            var typed = new System.Text.StringBuilder();
            while (Console.ReadKey(intercept: true) is { Key: not ConsoleKey.Enter } key)
                if (key.Key != ConsoleKey.Backspace) typed.Append(key.KeyChar); else if (typed.Length > 0) typed.Length--;
            Console.Error.WriteLine();
            return typed.ToString();
        };

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)] private static partial int NSS_Initialize(string directory, string certPrefix, string keyPrefix, string modules, uint flags);
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)] private static partial int NSS_NoDB_Init(string directory);
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)] private static partial nint SECMOD_OpenUserDB(string what);
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)] private static partial nint SECMOD_LoadUserModule(string what, nint parent, int recurse);
    [LibraryImport(Library)] private static partial void PK11_SetPasswordFunc(delegate* unmanaged[Cdecl]<nint, int, nint, nint> ask);
    [LibraryImport(Library)] private static partial nint PK11_GetTokenName(nint slot);
    [LibraryImport(Library)] private static partial nint PK11_ListCerts(int kind, nint context);
    [LibraryImport(Library)] private static partial void CERT_DestroyCertList(nint list);
    [LibraryImport(Library)] private static partial int CERT_GetCertificateDer(nint cert, Item* der);
    [LibraryImport(Library)] private static partial nint CERT_DupCertificate(nint cert);
    [LibraryImport(Library)] private static partial nint PK11_FindKeyByAnyCert(nint cert, nint context);
    [LibraryImport(Library)] private static partial int PK11_SignatureLen(nint key);
    [LibraryImport(Library)] private static partial int PK11_Sign(nint key, Item* signature, Item* hash);
    [LibraryImport(Library)] private static partial void SECKEY_DestroyPrivateKey(nint key);
    [LibraryImport(Library)] private static partial nint PK11_GetSlotFromPrivateKey(nint key);
    [LibraryImport(Library)] private static partial void PK11_FreeSlot(nint slot);
    [LibraryImport(Library)] private static partial nint PK11_ExportEncryptedPrivKeyInfo(nint slot, int cipher, Item* password, nint key, int rounds, nint context);
    [LibraryImport("libnssutil3.so", EntryPoint = "SECOID_FindOIDTag_Util")] private static partial int SECOID_FindOIDTag(Item* oid);
    [LibraryImport(Library)] private static partial nint PK11_GetAllTokens(CULong mechanism, int writable, int loadCerts, nint context);
    [LibraryImport(Library)] private static partial nint PK11_ListCertsInSlot(nint slot);
    [LibraryImport(Library)] private static partial void PK11_FreeSlotList(nint slots);
    [LibraryImport(Library)] private static partial int PK11_NeedLogin(nint slot);
    [LibraryImport(Library)] private static partial int PK11_IsLoggedIn(nint slot, nint context);
    [LibraryImport("libnssutil3.so", EntryPoint = "PORT_FreeArena_Util")] private static partial void PORT_FreeArena(nint arena, int wipe);
    [LibraryImport("libnssutil3.so", StringMarshalling = StringMarshalling.Utf8)] private static partial nint PORT_Strdup_Util(string text);
}

/// <summary>An RSA key in the store. .NET works out what to sign, and the store signs it.</summary>
internal sealed class StoreRsa : RSA
{
    private readonly nint _key;
    private readonly RSA _public;
    internal StoreRsa(nint key, RSA publicKey) { (_key, _public) = (key, publicKey); KeySizeValue = publicKey.KeySize; }
    ~StoreRsa() => Nss.Forget(_key);

    public override KeySizes[] LegalKeySizes => _public.LegalKeySizes;
    public override RSAParameters ExportParameters(bool includePrivateParameters) =>
        includePrivateParameters ? throw new CryptographicException("The private key stays in the certificate store.") : _public.ExportParameters(false);
    public override void ImportParameters(RSAParameters parameters) => throw new NotSupportedException();
    public override bool VerifyHash(byte[] hash, byte[] signature, HashAlgorithmName hashAlgorithm, RSASignaturePadding padding) => _public.VerifyHash(hash, signature, hashAlgorithm, padding);

    public override byte[] SignHash(byte[] hash, HashAlgorithmName hashAlgorithm, RSASignaturePadding padding)
    {
        if (padding != RSASignaturePadding.Pkcs1) throw new CryptographicException("The certificate store signs with PKCS #1 padding only.");
        var info = new AsnWriter(AsnEncodingRules.DER);
        using (info.PushSequence())
        {
            using (info.PushSequence()) { info.WriteObjectIdentifier(CryptoConfig.MapNameToOID(hashAlgorithm.Name!)!); info.WriteNull(); }
            info.WriteOctetString(hash);
        }
        byte[] signature = Nss.Sign(_key, info.Encode());
        GC.KeepAlive(this);
        return signature;
    }
}

/// <summary>An elliptic curve key in the store.</summary>
internal sealed class StoreEcdsa : ECDsa
{
    private readonly nint _key;
    private readonly ECDsa _public;
    internal StoreEcdsa(nint key, ECDsa publicKey) { (_key, _public) = (key, publicKey); KeySizeValue = publicKey.KeySize; }
    ~StoreEcdsa() => Nss.Forget(_key);

    public override KeySizes[] LegalKeySizes => _public.LegalKeySizes;
    public override ECParameters ExportParameters(bool includePrivateParameters) =>
        includePrivateParameters ? throw new CryptographicException("The private key stays in the certificate store.") : _public.ExportParameters(false);
    public override bool VerifyHash(byte[] hash, byte[] signature) => _public.VerifyHash(hash, signature);

    public override byte[] SignHash(byte[] hash)
    {
        byte[] signature = Nss.Sign(_key, hash);
        GC.KeepAlive(this);
        return signature;
    }
}
