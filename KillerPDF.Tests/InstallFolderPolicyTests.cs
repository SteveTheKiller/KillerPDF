using KillerLauncher;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>
/// The update handoff (issue 577). Just before it starts the installer, the running app tests whether
/// it can write its own folder by creating a probe file there with delete-on-close. A virus scanner
/// that opens the new file keeps it listed after the app closes it, so the installer's walk of the
/// installed folder met a file the manifest does not name and refused the folder.
/// </summary>
public sealed class InstallFolderPolicyTests
{
    // The exact names 1.9.11, 2.0.0 and later copies create: UpdateService.CanWriteTo and
    // UpdateService.Extras.CanCreateFileIn, each a "N" format Guid.
    [Theory]
    [InlineData(".upd_write_0f8fad5bd9cb469fa16570867728950e.tmp")]
    [InlineData(".kp_write_7c9e6679742540de944be07fc1f90ae7.tmp")]
    [InlineData(".UPD_WRITE_0F8FAD5BD9CB469FA16570867728950E.TMP")]
    public void TheAppsOwnWriteProbeDoesNotMakeTheFolderForeign(string name)
        => Assert.True(InstallFolderPolicy.IsUpdateWriteProbe(name));

    // Anything else unlisted still marks the folder as not ours, so an install never moves aside
    // and deletes a folder that holds someone else's files.
    [Theory]
    [InlineData("notes.txt")]
    [InlineData(".upd_write_.tmp")]
    [InlineData(".upd_write_0f8fad5bd9cb469fa16570867728950.tmp")]
    [InlineData(".upd_write_0f8fad5bd9cb469fa16570867728950ex.tmp")]
    [InlineData(".upd_write_0f8fad5b-d9cb-469f-a165-70867728950e.tmp")]
    [InlineData(".upd_write_zf8fad5bd9cb469fa16570867728950e.tmp")]
    [InlineData(".upd_write_0f8fad5bd9cb469fa16570867728950e.tmp.exe")]
    [InlineData("sub/.upd_write_0f8fad5bd9cb469fa16570867728950e.tmp")]
    [InlineData(".other_write_0f8fad5bd9cb469fa16570867728950e.tmp")]
    [InlineData("")]
    public void AnyOtherUnlistedNameStillMakesTheFolderForeign(string name)
        => Assert.False(InstallFolderPolicy.IsUpdateWriteProbe(name));
}
