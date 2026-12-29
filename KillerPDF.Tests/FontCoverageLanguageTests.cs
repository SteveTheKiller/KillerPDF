using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests
{
    public class FontCoverageLanguageTests
    {
        // A phone's font without serifs can be one the engine can't read. The one with serifs then has every language too, and
        // the first of them by name is Hong Kong's.
        [Theory]
        [InlineData("はじめに", "Noto Serif CJK JP")]
        [InlineData("소개", "Noto Serif CJK KR")]
        [InlineData("ㄅㄆ", "Noto Serif CJK TC")]
        [InlineData("简介", "Noto Serif CJK SC")]
        public void EastAsianTextGetsTheSerifFontOfItsOwnLanguageFirst(string text, string family) =>
            Assert.Equal(family, FontCoverage.FamiliesFor(text).First(name => name.StartsWith("Noto Serif CJK", StringComparison.Ordinal)));
    }
}
