using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>On Linux the certificate store is not Windows', so the messages that name it drop the name in every language
/// (Linux/Platform/WithoutWindows.cs, applied through Linux/wpf2cs.py).</summary>
public sealed class LinuxStoreWordingTests
{
    public static TheoryData<string> Keys => new() { "Str_Dlg_NoRecipientCertificate", "Str_Sign_FromStore", "Str_Sign_NoStoreCert" };

    [Theory]
    [MemberData(nameof(Keys))]
    public void TheStoreIsNamedWithoutWindowsAndWithoutAGapWhereTheNameWas(string key)
    {
        foreach (string file in Directory.GetFiles(Path.Combine(RepoRoot(), "Strings"), "*.xaml"))
        {
            Match found = Regex.Match(File.ReadAllText(file), $"x:Key=\"{key}\">(.*?)</sys:String>", RegexOptions.Singleline);
            Assert.True(found.Success, $"{key} is missing from {Path.GetFileName(file)}");
            string linux = WithoutWindows.Unnamed(found.Groups[1].Value);

            Assert.DoesNotContain("Windows", linux);
            Assert.DoesNotMatch(@"[\p{IsCJKUnifiedIdeographs}\p{IsHiragana}\p{IsKatakana}、，。] [\p{IsCJKUnifiedIdeographs}\p{IsHiragana}\p{IsKatakana}]", linux);
            Assert.DoesNotContain("  ", linux);
        }
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "KillerPDF.csproj"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("KillerPDF.csproj");
    }
}
