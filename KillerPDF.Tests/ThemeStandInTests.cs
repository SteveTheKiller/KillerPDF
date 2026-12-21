using System.Collections.Generic;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

// On Linux the desktop's high contrast setting shows Black in place of the saved theme. Nothing about that is saved,
// and the saved theme comes back when the desktop turns contrast off.
[Collection(nameof(ThemeStandInTests))]
public sealed class ThemeStandInTests
{
    private static void WithSettings(Dictionary<string, string> saved, System.Action body)
    {
        _ = System.IO.Packaging.PackUriHelper.UriSchemePack;   // the theme's font stacks are pack URIs
        var get = ThemeManager.GetSetting;
        var set = ThemeManager.SetSetting;
        ThemeManager.GetSetting = key => saved.TryGetValue(key, out string? value) ? value : null;
        ThemeManager.SetSetting = (key, value) => saved[key] = value;
        try
        {
            ThemeManager.Initialize();
            body();
        }
        finally
        {
            ThemeManager.StandIn(null);
            ThemeManager.GetSetting = get;
            ThemeManager.SetSetting = set;
            ThemeManager.Initialize();
        }
    }

    [Fact]
    public void AStandInShowsWithoutSavingAndTheSavedThemeComesBack()
    {
        var saved = new Dictionary<string, string> { ["Theme"] = "Dark" };
        WithSettings(saved, () =>
        {
            ThemeManager.StandIn(Theme.Black);
            ThemeManager.Reload();
            ThemeManager.ApplyAccent(Theme.Dark, Accent.Teal);

            Assert.Equal(Theme.Black, ThemeManager.Current);
            Assert.Equal("Dark", saved["Theme"]);

            ThemeManager.StandIn(null);
            Assert.Equal(Theme.Dark, ThemeManager.Current);
            Assert.Equal("Teal", saved["DarkAccent"]);
        });
    }

    [Fact]
    public void PickingAThemeDuringAStandInSavesItAndEndsTheStandIn()
    {
        var saved = new Dictionary<string, string> { ["Theme"] = "Dark" };
        WithSettings(saved, () =>
        {
            ThemeManager.StandIn(Theme.Black);
            ThemeManager.Apply(Theme.Light);

            Assert.Equal(Theme.Light, ThemeManager.Current);
            Assert.Equal("Light", saved["Theme"]);
        });
    }
}
