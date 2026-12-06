using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

// The file dialog lists a OneDrive folder only while Explorer's navigation pane shows it: the account is
// signed in and OneDrive has its pinned entry under Desktop\NameSpace. An account key and folder left behind
// after OneDrive is signed out or uninstalled must not bring it back.
public sealed class OneDriveFoldersTests
{
    [Fact]
    public void NoAccountsListsNothing()
    {
        Assert.Empty(OneDriveFolders.Shown([], [(@"C:\Users\a\OneDrive", true)]));
    }

    [Fact]
    public void AnAccountExplorerDoesNotShowIsLeftOut()
    {
        // Signed out or uninstalled: the account's folder is still recorded, but Explorer has no entry for it.
        Assert.Empty(OneDriveFolders.Shown([@"C:\Users\a\OneDrive"], []));
        // Explorer's entry is there but unpinned, so the navigation pane hides it.
        Assert.Empty(OneDriveFolders.Shown([@"C:\Users\a\OneDrive"], [(@"C:\Users\a\OneDrive", false)]));
    }

    [Fact]
    public void EachAccountExplorerShowsIsListedOnceInAccountOrder()
    {
        string personal = @"C:\Users\a\OneDrive";
        string work = @"C:\Users\a\OneDrive - Contoso";

        var shown = OneDriveFolders.Shown(
            [work, personal, @"C:\Users\a\OneDrive\", @"C:\Users\a\OneDrive - Gone"],
            [(@"c:\users\a\onedrive\", true), (work, true)]);

        Assert.Equal([work, personal], shown);
    }
}
