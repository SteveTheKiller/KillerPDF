using System.Windows.Input;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

// What a key types is asked of Windows, for whatever keyboard layout this PC has.
public sealed class KeyLayoutTests
{
    // Every key that can type punctuation, on any layout. The number pad is left out: its keys type
    // characters that Windows finds on the main keys, with Shift, when it's asked the other way round.
    private static readonly Key[] Punctuation =
        [.. Enum.GetValues<Key>().Distinct().Where(key => key is >= Key.D0 and <= Key.D9 or >= Key.OemSemicolon and <= Key.OemQuotes)];

    [Fact]
    public void AKeysCharacterIsTheOneWindowsFindsAgainWithoutShift()
    {
        var typed = Punctuation.Select(key => KeyLayout.CharFor(key, shift: false)).Where(character => character != '\0').ToList();

        Assert.True(typed.Count >= 10, string.Concat(typed));
        Assert.All(typed, character => Assert.True(KeyLayout.TypedUnshifted(character), character.ToString()));
    }

    [Fact]
    public void ShiftTypesAnotherCharacter() => Assert.All(
        Punctuation.Where(key => KeyLayout.CharFor(key, false) != '\0' && KeyLayout.CharFor(key, true) != '\0'),
        key => Assert.NotEqual(KeyLayout.CharFor(key, false), KeyLayout.CharFor(key, true)));

    [Theory]
    [InlineData(Key.F5)]
    [InlineData(Key.Left)]
    [InlineData(Key.LeftShift)]
    [InlineData(Key.None)]
    public void AKeyThatTypesNothingHasNoCharacter(Key key) => Assert.Equal('\0', KeyLayout.CharFor(key, false));

    [Fact]
    public void AskingTwiceGivesTheSameAnswer() => Assert.All(Punctuation, key =>
        Assert.Equal(KeyLayout.CharFor(key, true), KeyLayout.CharFor(key, true)));
}
