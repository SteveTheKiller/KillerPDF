using System.IO;
using System.Security;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

// Who signed a file is read from the check that verified it, never from the file a second time. The .NET
// runtime's own library is signed in the file itself, so it stands in for a signed release.
public sealed class VerifiedSignerTests : IDisposable
{
    private static readonly string Signed =
        Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location)!, "coreclr.dll");

    private readonly string _folder =
        Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "KillerPDF.Tests", "signer-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void ReplacingTheFileAfterTheCheckDoesNotChangeItsSigner()
    {
        string copy = Copy();
        var plain = CodeSignature.Inspect(copy);
        Assert.True(plain.valid && plain.thumb.Length == 40, plain.subject);

        var replaced = CodeSignature.Inspect(copy, afterVerify: () => File.WriteAllBytes(copy, [0x4d, 0x5a, 0, 0]));

        Assert.Equal(plain, replaced);
        Assert.Equal([0x4d, 0x5a, 0, 0], File.ReadAllBytes(copy));
    }

    [Fact]
    public void AChangedFileIsNotValidAndCannotReplaceAnything()
    {
        string changed = Copy();
        using (var file = new FileStream(changed, FileMode.Open, FileAccess.ReadWrite))
        {
            file.Position = file.Length / 2;
            int old = file.ReadByte();
            file.Position--;
            file.WriteByte((byte)(old ^ 0xFF));
        }

        Assert.False(CodeSignature.GetSignerInfo(changed).valid);
        Assert.False(CodeSignature.MayReplace(Signed, changed));
        Assert.False(CodeSignature.MayReplace(changed, Signed));
        Assert.True(CodeSignature.MayReplace(Signed, Signed));
    }

    [Fact]
    public void AFileWithoutASignatureHasNoSigner()
    {
        string unsigned = typeof(VerifiedSignerTests).Assembly.Location;

        Assert.Equal((false, "(not signed)", "(none)"), CodeSignature.GetSignerInfo(unsigned));
        Assert.Null(CodeSignature.Signer(unsigned));
        Assert.Null(CodeSignature.Signer(Path.Combine(_folder, "missing.exe")));
        Assert.Throws<SecurityException>(() => PublisherChain.Verify(unsigned));
    }

    [Fact]
    public void TheSignerIsTheWholeCertificate()
    {
        using var signer = CodeSignature.Signer(Signed);

        Assert.NotNull(signer);
        Assert.Equal(CodeSignature.GetSignerInfo(Signed).thumb, signer.Thumbprint);
        Assert.Contains("CN=", signer.Subject, StringComparison.Ordinal);
    }

    private string Copy()
    {
        string copy = Path.Combine(_folder, "app.dll");
        File.Copy(Signed, copy);
        return copy;
    }
}
