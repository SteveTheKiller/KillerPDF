// Linux/Platform/ScreenColor.cs on a phone: Android lets no app read another's pixels, so there is no color to pick off the screen.
namespace KillerPDF.Services;

internal static partial class ScreenColor
{
    internal static Task<Avalonia.Media.Color?> PickAsync(KillerFamily.Compat.Window owner) => Task.FromResult<Avalonia.Media.Color?>(null);
}
