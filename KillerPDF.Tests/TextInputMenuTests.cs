using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using KillerPDF.Controls;
using Xunit;

namespace KillerPDF.Tests;

// 2.0.1: every text box's right-click menu is the family tile card (KillerUI Controls/TextInputMenu.cs), three by two with
// Cut, Copy and Paste over Undo, Redo and Select All, in place of WPF's stock list. A tile whose command can't run is dimmed.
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
    private static List<(string Name, bool On)> Tiles(ContextMenu card) => Buttons(card).ConvertAll(button =>
        (System.Windows.Automation.AutomationProperties.GetName(button), button.IsEnabled));

    private static List<Button> Buttons(ContextMenu card)
    {
        var found = new List<Button>();
        void Walk(object node)
        {
            if (node is Button button) found.Add(button);
            if (node is DependencyObject parent)
                foreach (object child in LogicalTreeHelper.GetChildren(parent)) Walk(child);
        }
        foreach (object item in card.Items) Walk(item);
        return found;
    }

    private static ContextMenu Card(Control box) => TextInputMenu.Fill(new ContextMenu { Tag = TextInputMenu.Tag }, box);

    [Fact]
    public void AnEmptySelectionDimsCutAndCopyAndTheTilesRunThreeByTwo() => RunSta(() =>
    {
        var box = new TextBox { Text = "page" };
        var card = Card(box);
        var tiles = Tiles(card);
        Assert.Equal(6, tiles.Count);
        Assert.StartsWith("Str_Ctx_Cut", tiles[0].Name);
        Assert.StartsWith("Str_Kb_Undo", tiles[3].Name);
        Assert.StartsWith("Str_Kb_Redo", tiles[4].Name);
        Assert.StartsWith("Str_Ctx_SelectAll", tiles[5].Name);
        Assert.False(tiles[0].On);   // Cut
        Assert.False(tiles[1].On);   // Copy
        Assert.True(tiles[5].On);    // Select All
        // The family card's full width of three columns, 276 and its 44 of halo, not the two-column card's 236.
        Assert.InRange(card.MaxWidth, 300, 340);
    });

    [Fact]
    public void UndoAndRedoLightOnlyWithSomethingToTakeBackAndTheirTilesDoIt() => RunSta(() =>
    {
        // WPF records undo only for a box with a presentation source; this one's window is never made visible.
        var box = new TextBox { Text = "page" };
        using var host = new System.Windows.Interop.HwndSource(new System.Windows.Interop.HwndSourceParameters("undo") { WindowStyle = 0 }) { RootVisual = box };
        var fresh = Tiles(Card(box));
        Assert.False(fresh[3].On);   // nothing typed yet
        Assert.False(fresh[4].On);
        box.AppendText(" one");
        Assert.Equal("page one", box.Text);
        var edited = Buttons(Card(box));
        Assert.True(edited[3].IsEnabled);
        Assert.False(edited[4].IsEnabled);
        edited[3].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.Equal("page", box.Text);
        var undone = Buttons(Card(box));
        Assert.True(undone[4].IsEnabled);
        undone[4].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.Equal("page one", box.Text);
    });

    [Fact]
    public void ASelectionLightsCutAndCopyAndAReadOnlyBoxKeepsCutDimmed() => RunSta(() =>
    {
        var box = new TextBox { Text = "page" };
        box.SelectAll();
        var lit = Tiles(Card(box));
        Assert.True(lit[0].On);
        Assert.True(lit[1].On);
        box.IsReadOnly = true;
        var locked = Tiles(Card(box));
        Assert.False(locked[0].On);   // Cut
        Assert.True(locked[1].On);    // Copy
        Assert.False(locked[2].On);   // Paste
    });

    [Fact]
    public void APasswordBoxNeverOffersCutOrCopy() => RunSta(() =>
    {
        var box = new PasswordBox { Password = "secret" };
        box.SelectAll();
        var tiles = Tiles(Card(box));
        Assert.False(tiles[0].On);
        Assert.False(tiles[1].On);
    });
}
