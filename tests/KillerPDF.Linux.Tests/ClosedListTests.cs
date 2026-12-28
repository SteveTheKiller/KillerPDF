using Avalonia.Controls;
using Avalonia.Markup.Xaml.MarkupExtensions;
using KillerPDF.Services;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;

namespace KillerPDF.Linux.Tests;

/// <summary>A drop-down that is closed shows its choice in the new language after the language changes, as on Windows.</summary>
public sealed class ClosedListTests
{
    [Fact]
    public void AClosedListShowsItsChoiceInTheNewLanguage() => Run(() =>
    {
        var entry = new ComboBoxItem { [!ContentControl.ContentProperty] = new DynamicResourceExtension("Str_Zoom_FitPage") };
        var list = new ComboBox { Items = { entry }, SelectedIndex = 0 };
        var window = new Window { Width = 300, Height = 200, Content = list };
        try
        {
            window.Show();
            Wait(300);
            Assert.Equal("Fit Page", list.SelectionBoxItem);
            LocaleManager.Apply(Locale.De);
            Wait(300);
            Assert.Equal("Ganze Seite anpassen", entry.Content);
            Assert.Equal("Ganze Seite anpassen", list.SelectionBoxItem);
        }
        finally { LocaleManager.Apply(Locale.EnUS); window.Close(); }
    });
}
