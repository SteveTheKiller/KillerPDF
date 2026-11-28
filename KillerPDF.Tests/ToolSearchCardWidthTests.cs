using Xunit;

namespace KillerPDF.Tests;

// Tool Search's results hang off the box and start at its width, but a long tool name beside its shortcut grows
// the card instead of being cut short with an ellipsis ("Production layouts and Bates batches" beside
// "Ctrl+Shift+D, Q" does not fit in the box's 280 px).
public sealed class ToolSearchCardWidthTests
{
    private static string Source() => ShellSource.Read("Shell", "ToolSearch.cs");

    [Fact]
    public void TheCardStartsAtTheBoxWidthAndGrows()
    {
        string source = Source();
        Assert.Contains("_toolSearchCard.SetBinding(MinWidthProperty, new Binding(nameof(ActualWidth)) { Source = _toolSearchBox });",
            source, StringComparison.Ordinal);
        Assert.DoesNotContain("_toolSearchCard.SetBinding(WidthProperty,", source, StringComparison.Ordinal);
    }

    [Fact]
    public void RowNamesAreNeverTrimmed()
    {
        string row = ShellSource.Between(Source(), "private Border ToolSearchRow(", "var keys = new TextBlock");
        Assert.DoesNotContain("TextTrimming", row, StringComparison.Ordinal);
    }
}
