using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace KillerPDF.Tests;

// 2.0.1: the Linux packages put Save as KillerPDF on pictures and Print with KillerPDF on PDFs in the right-click menus of
// Dolphin, Nemo and Caja (Linux/FileManager). They are menu entries only: none of them may claim a file type the way an
// application's desktop entry does, or the desktop would make it the default and a double-click would print or convert.
public sealed class FileManagerMenuTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Shell", "AnnotationCard.cs"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("KillerPDF repo root");
    }

    private static string Folder => Path.Combine(RepoRoot(), "Linux", "FileManager");

    /// <summary>The menu files, without the thumbnailer entry that shares their folder (ThumbnailerEntryTests).</summary>
    private static IEnumerable<string> Menus() =>
        Directory.GetFiles(Folder).Where(file => !file.EndsWith(".thumbnailer", StringComparison.Ordinal)).Order();

    /// <summary>The string each file's entry shows, by the file's name.</summary>
    private static string KeyOf(string file) => Path.GetFileName(file).Contains("images") ? "Str_Shell_SaveAsKillerPdf" : "Str_Shell_PrintWithKillerPdf";

    /// <summary>The locale a desktop file names a language by: the language alone, but Brazilian Portuguese and the two
    /// Chinese scripts keep their region, as the language files do.</summary>
    private static string Locale(string language) => language is "pt-BR" or "zh-CN" or "zh-TW" ? language.Replace('-', '_') : language.Split('-')[0];

    private static string? Value(string xaml, string key) =>
        Regex.Match(xaml, "x:Key=\"" + key + "\">([^<]*)<") is { Success: true } m ? System.Net.WebUtility.HtmlDecode(m.Groups[1].Value) : null;

    public static TheoryData<string> Files()
    {
        var data = new TheoryData<string>();
        foreach (string file in Menus()) data.Add(Path.GetFileName(file));
        return data;
    }

    [Fact]
    public void EachFileManagerHasBothEntries()
    {
        var names = Menus().Select(file => Path.GetFileName(file)!).ToArray();
        Assert.Equal(["caja-images.desktop", "caja-print.desktop", "dolphin-images.desktop", "dolphin-print.desktop",
            "nemo-images.nemo_action", "nemo-print.nemo_action"], names);
    }

    [Theory, MemberData(nameof(Files))]
    public void EveryLanguageNamesTheEntryAsTheAppDoes(string name)
    {
        string text = File.ReadAllText(Path.Combine(Folder, name));
        string key = KeyOf(name);
        var languages = Directory.GetFiles(Path.Combine(RepoRoot(), "Strings"), "*.xaml");
        Assert.Equal(28, languages.Length);
        foreach (string language in languages)
        {
            string code = Path.GetFileNameWithoutExtension(language);
            string? expected = Value(File.ReadAllText(language), key);
            Assert.False(string.IsNullOrEmpty(expected), $"{code} has no {key}");
            string line = code == "en-US" ? "Name=" : $"Name[{Locale(code)}]=";
            Assert.Contains("\n" + line + expected + "\n", text.Replace("\r", ""));
        }
    }

    /// <summary>The list on the app's dock icon. The app has no text of its own that says only New Window, so this checks that
    /// each language has a name and that none was left in English.</summary>
    [Fact]
    public void EveryLanguageNamesNewWindowInTheDockList()
    {
        string text = File.ReadAllText(Path.Combine(RepoRoot(), "Linux", "AppImage", "net.killerpdf.KillerPDF.desktop")).Replace("\r", "");
        const string group = "\n[Desktop Action new-window]\n";
        string action = text[(text.IndexOf(group, StringComparison.Ordinal) + group.Length)..].Split("\n[")[0];
        var names = Regex.Matches(action, @"^Name(?:\[(\w+)\])?=(.*)$", RegexOptions.Multiline)
            .Select(m => (Language: m.Groups[1].Value, Name: m.Groups[2].Value.Trim())).ToList();
        var languages = Directory.GetFiles(Path.Combine(RepoRoot(), "Strings"), "*.xaml").Select(file => Path.GetFileNameWithoutExtension(file)!)
            .Select(code => code == "en-US" ? "" : Locale(code)).ToList();
        Assert.Equal(28, languages.Count);
        Assert.Equal(languages.Order(StringComparer.Ordinal), names.Select(n => n.Language).Order(StringComparer.Ordinal));
        Assert.All(names, n => Assert.NotEqual("", n.Name));
        Assert.Equal([""], names.Where(n => n.Name == "New Window").Select(n => n.Language));
    }

    [Theory, MemberData(nameof(Files))]
    public void TheEntryRunsTheInstalledCommandOnTheSelection(string name)
    {
        string text = File.ReadAllText(Path.Combine(Folder, name)).Replace("\r", "");
        string exec = Regex.Match(text, "^Exec=(.*)$", RegexOptions.Multiline).Groups[1].Value;
        // Printing takes one file a run. Dolphin and Caja run a %f command once for each file chosen; Nemo has no such
        // field, so its entry offers itself for one file at a time and passes that one with %F.
        string print = name.StartsWith("nemo") ? "killerpdf --print %F --shell" : "killerpdf --print %f --shell";
        Assert.Equal(name.Contains("images") ? "killerpdf --images-to-pdf %F" : print, exec);
        if (name == "nemo-print.nemo_action") Assert.Contains("\nSelection=s\n", text);
        Assert.Contains("net.killerpdf.KillerPDF", text);   // the icon
    }

    [Theory, MemberData(nameof(Files))]
    public void NoEntryCanBecomeADefaultApp(string name)
    {
        string text = File.ReadAllText(Path.Combine(Folder, name)).Replace("\r", "");
        Assert.DoesNotContain("Type=Application", text);
        Assert.DoesNotContain("\nTerminal=", text);
    }
}
