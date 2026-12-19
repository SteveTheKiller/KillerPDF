// Linux packages carry no Windows signature to read a publisher from, so the About card names the one the packages do.
// The thumbprint row still says None.
using KillerPDF.Services;

namespace KillerPDF.Features.About;

internal sealed partial class AboutController
{
    partial void AdjustSignature(ref bool valid, ref string subject, ref string thumbprint) => (valid, subject) = (true, AppInfo.AkaName);
}
