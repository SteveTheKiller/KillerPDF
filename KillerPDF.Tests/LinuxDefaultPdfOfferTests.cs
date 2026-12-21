using Xunit;

namespace KillerPDF.Tests;

/// <summary>On Linux the app offers once, on its first start, to become the default PDF app, as the Windows installer
/// does (Linux/Platform/DefaultPdfOffer.cs).</summary>
public sealed class LinuxDefaultPdfOfferTests
{
    private const string Entry = "net.killerpdf.KillerPDF.desktop";

    [Fact]
    public void ItOffersWhenAnotherAppOpensPdfs() =>
        Assert.True(DefaultPdfOffer.ShouldOffer("org.gnome.Evince.desktop", alreadyAsked: false, entryInstalled: true));

    [Fact]
    public void ItOffersWhenNoAppOpensPdfs() =>
        Assert.True(DefaultPdfOffer.ShouldOffer("", alreadyAsked: false, entryInstalled: true));

    [Fact]
    public void ItStaysQuietWhenItIsTheDefaultAlready() =>
        Assert.False(DefaultPdfOffer.ShouldOffer(Entry + "\n", alreadyAsked: false, entryInstalled: true));

    [Fact]
    public void ItAsksOnlyOnce() =>
        Assert.False(DefaultPdfOffer.ShouldOffer("org.gnome.Evince.desktop", alreadyAsked: true, entryInstalled: true));

    [Fact]
    public void ItStaysQuietWithoutAMenuEntryToPointAt() =>
        Assert.False(DefaultPdfOffer.ShouldOffer("org.gnome.Evince.desktop", alreadyAsked: false, entryInstalled: false));

    [Fact]
    public void ItStaysQuietWhenTheDesktopCannotSayOrSetTheDefault() =>
        Assert.False(DefaultPdfOffer.ShouldOffer(null, alreadyAsked: false, entryInstalled: true));
}
