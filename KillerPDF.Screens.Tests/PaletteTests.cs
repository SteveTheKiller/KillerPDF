using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>The phone starts with the same accent as the Windows app (Services/AppTheme.cs).</summary>
    public sealed class PaletteTests
    {
        [Theory]
        [InlineData("Dark", "Green")]
        [InlineData("Light", "Green")]
        [InlineData("Black", "Green")]
        [InlineData("98SE", "Blue")]
        [InlineData("TrashPolka", "Red")]
        public void FirstAccentMatchesTheWindowsApp(string theme, string accent) =>
            Assert.Equal(accent, Palette.FirstAccent(theme));
    }
}
