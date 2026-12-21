using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using KillerPDF.Controls;
using Xunit;

namespace KillerPDF.Tests;

// 2.0.1: every text box's right-click menu is the family tile card (KillerUI Controls/TextInputMenu.cs), two by two with
// Cut and Copy over Paste and Select All, in place of WPF's stock list. A tile whose command can't run is dimmed.
public sealed class TextInputMenuTests
{
    private static void RunSta(Action action)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try { _ = System.IO.Packaging.PackUriHelper.UriSchemePack; action(); }
            catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
    }

    /// <summary>The card's tiles in order, by name, and whether each can be clicked.</summary>
    private static List<(string Name, bool On)> Tiles(ContextMenu card)
    {
        var found = new List<(string, bool)>();
        void Walk(object node)
        {
            if (node is Button button) found.Add((System.Windows.Automation.AutomationProperties.GetName(button), button.IsEnabled));
            if (node is DependencyObject parent)
                foreach (object child in LogicalTreeHelper.GetChildren(parent)) Walk(child);
        }
        foreach (object item in card.Items) Walk(item);
        return found;
    }

    [Fact]
    public void AnEmptySelectionDimsCutAndCopyAndTheTilesRunTwoByTwo() => RunSta(() =>
    {
        var box = new TextBox { Text = "page" };
        var card = TextInputMenu.Fill(new ContextMenu { Tag = TextInputMenu.Tag }, box);
        var tiles = Tiles(card);
        Assert.Equal(4, tiles.Count);
        Assert.StartsWith("Str_Ctx_Cut", tiles[0].Name);
        Assert.StartsWith("Str_Ctx_SelectAll", tiles[3].Name);
        Assert.False(tiles[0].On);   // Cut
        Assert.False(tiles[1].On);   // Copy
        Assert.True(tiles[3].On);    // Select All
        // Two columns of the family card's three: well short of its 320, not four wide tiles across it.
        Assert.InRange(card.MaxWidth, 220, 250);
    });

    [Fact]
    public void ASelectionLightsCutAndCopyAndAReadOnlyBoxKeepsCutDimmed() => RunSta(() =>
    {
        var box = new TextBox { Text = "page" };
        box.SelectAll();
        var lit = Tiles(TextInputMenu.Fill(new ContextMenu { Tag = TextInputMenu.Tag }, box));
        Assert.True(lit[0].On);
        Assert.True(lit[1].On);
        box.IsReadOnly = true;
        var locked = Tiles(TextInputMenu.Fill(new ContextMenu { Tag = TextInputMenu.Tag }, box));
        Assert.False(locked[0].On);   // Cut
        Assert.True(locked[1].On);    // Copy
        Assert.False(locked[2].On);   // Paste
    });

    [Fact]
    public void APasswordBoxNeverOffersCutOrCopy() => RunSta(() =>
    {
        var box = new PasswordBox { Password = "secret" };
        box.SelectAll();
        var tiles = Tiles(TextInputMenu.Fill(new ContextMenu { Tag = TextInputMenu.Tag }, box));
        Assert.False(tiles[0].On);
        Assert.False(tiles[1].On);
    });
}
