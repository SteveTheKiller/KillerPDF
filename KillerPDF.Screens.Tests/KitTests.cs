using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>What the app hands to the shared kit of the phone apps (Screens/Kit).</summary>
    public sealed class KitTests
    {
        [Fact]
        public Task ATapThatFailsSaysWhatWentWrong() => Phone.Run(phone =>
        {
            var tap = phone.App.Kit.Button(new Border(), "Save", () => throw new IOException("The disk is full."));
            tap.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            phone.Settle();
            Assert.True(phone.Shows("The disk is full."));
            Assert.Equal("The disk is full.", Assert.Single(phone.Host.Problems).Message);
            phone.Host.Problems.Clear();   // it was meant to go wrong
        });

        // Android gets nothing but a control's name from Avalonia 12.2.
        [Fact]
        public Task TheChosenRowSaysSoInItsName() => Phone.Run(phone =>
        {
            var kit = phone.App.Kit;
            Assert.Equal("Blue", AutomationProperties.GetName(kit.Row("Blue", () => { })));
            string? chosen = AutomationProperties.GetName(kit.Row("Blue", () => { }, isChosen: true));
            Assert.StartsWith("Blue, ", chosen);
            Assert.True(chosen!.Length > "Blue, ".Length);
        });
    }
}
