using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using KillerPDF.Controls;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

// The Animations box in App Settings: what it saves, and that everything that moves asks it.
[Collection(nameof(ThemeStandInTests))]
public sealed class AnimationSwitchTests
{
    [Fact]
    public void TheChoiceIsSavedAndReadAtTheNextStart()
    {
        _ = System.IO.Packaging.PackUriHelper.UriSchemePack;   // the theme's font stacks are pack URIs
        var saved = new Dictionary<string, string>();
        var (get, set) = (ThemeManager.GetSetting, ThemeManager.SetSetting);
        ThemeManager.GetSetting = key => saved.TryGetValue(key, out string? value) ? value : null;
        ThemeManager.SetSetting = (key, value) => saved[key] = value;
        try
        {
            Assert.True(AnimationSwitch.On);
            AnimationSwitch.On = false;
            Assert.Equal(0, Anim.Length(280).TimeSpan.TotalMilliseconds);

            Anim.Enabled = true;   // a new start knows only what was saved
            AnimationSwitch.Start();
            Assert.False(Anim.Enabled);

            AnimationSwitch.On = true;
            Assert.Equal(280, Anim.Length(280).TimeSpan.TotalMilliseconds);
        }
        finally { (ThemeManager.GetSetting, ThemeManager.SetSetting) = (get, set); Anim.Enabled = true; }
    }

    /// <summary>SOURCE PIN: an animation with a length of its own would go on moving with the box off. Those that run until
    /// they're stopped aren't motion for show: the busy rings and the eraser's outline say what is going on.</summary>
    [Fact]
    public void EveryAnimationTakesItsLengthFromTheSwitch()
    {
        var fixedLengths = new List<string>();
        foreach (string file in Sources())
        {
            if (Path.GetFileName(file) == "TabTitleScroll.cs") continue;   // it doesn't start at all with animations off
            string text = File.ReadAllText(file);
            foreach (Match made in Regex.Matches(text, @"new (?:[\w.]+\.)?(?:Double|GridLength|Color|Thickness)Animation\b[^;]*;"))
                if (made.Value.Contains("TimeSpan.From", StringComparison.Ordinal) && !made.Value.Contains("RepeatBehavior.Forever", StringComparison.Ordinal))
                    fixedLengths.Add($"{Path.GetFileName(file)}:{text[..made.Index].Count(c => c == '\n') + 1}");
            if (Regex.IsMatch(text, "<Popup [^>]*PopupAnimation=\"Fade\"")) fixedLengths.Add(Path.GetFileName(file) + " has a popup that always fades");
            if (text.Contains("ClientAreaAnimation)", StringComparison.Ordinal)) fixedLengths.Add(Path.GetFileName(file) + " asks the system");
        }
        Assert.True(fixedLengths.Count == 0, string.Join(Environment.NewLine, fixedLengths));
    }

    /// <summary>SOURCE PIN: both systems read the saved choice at startup, and App Settings again after Clear all Data.</summary>
    [Fact]
    public void BothSystemsReadTheSavedChoice()
    {
        Assert.Contains("AnimationSwitch.Start();", File.ReadAllText(Path.Combine(Root(), "App.xaml.cs")));
        Assert.Contains("AnimationSwitch.Start();", File.ReadAllText(Path.Combine(Root(), "Linux", "App.cs")));
        Assert.Contains("Controls.Anim.Enabled = Controls.AnimationSwitch.On", File.ReadAllText(Path.Combine(Root(), "Shell", "AppSettings.cs")));
    }

    private static IEnumerable<string> Sources() => new[] { "Shell", "Controls", "Features", Path.Combine("Linux", "Platform") }
        .Select(folder => Path.Combine(Root(), folder)).Where(Directory.Exists)
        .SelectMany(folder => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        .Where(file => file.EndsWith(".cs", StringComparison.Ordinal) || file.EndsWith(".xaml", StringComparison.Ordinal));

    private static string Root([CallerFilePath] string file = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, ".."));
}
