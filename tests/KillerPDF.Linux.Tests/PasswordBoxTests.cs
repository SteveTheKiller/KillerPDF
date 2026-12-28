using Avalonia.Input;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;

namespace KillerPDF.Linux.Tests;

public sealed class PasswordBoxTests
{
    // An input method shows what is typed in its list of characters, in plain sight. Windows turns it off in a password box.
    [Fact]
    public void AnInputMethodIsOffInAPasswordBox() => Run(() =>
        Assert.False(InputMethod.GetIsInputMethodEnabled(new KillerFamily.Compat.PasswordBox())));
}
