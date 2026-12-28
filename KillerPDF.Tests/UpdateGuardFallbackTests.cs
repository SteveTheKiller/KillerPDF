using System;
using System.IO;
using KillerPDF.Controls;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

public sealed class UpdateGuardFallbackTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async System.Threading.Tasks.Task GuardFailureHonorsRequestedReportAndStillReopensTheApp(bool showReport, bool reportLaunchFails)
    {
        string root = Path.Combine(Path.GetTempPath(), "killerpdf-guard-boundary-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string target = Path.Combine(root, "app.exe");
            string download = Path.Combine(root, "download.exe");
            string calls = Path.Combine(root, "launches.txt");
            string reopen = "\"" + Path.Combine(root, "book to reopen.pdf") + "\"";
            File.WriteAllText(target, "inert installed image");
            UpdateImagePublication.RememberVerified(download, new string('A', 64), new string('B', 40));
            string prelude = "$fixtureCalls = '" + calls.Replace("'", "''") + "'\n" +
                "$fixtureReportFails = " + (reportLaunchFails ? "$true" : "$false") + "\n" + """
$ErrorActionPreference = 'Stop'
function Add-Type { throw 'Fixture guard unavailable' }
function New-Object { throw 'Fixture guard unavailable' }
function Start-Process {
    param($FilePath, $ArgumentList)
    [IO.File]::AppendAllText($fixtureCalls, $FilePath + '|' + $ArgumentList + [Environment]::NewLine)
    if ($fixtureReportFails -and [IO.Path]::GetFileName($FilePath) -eq 'notepad.exe') { throw 'Fixture report launch failed' }
}
""";
            string script = prelude + "\n" + UpdateImagePublication.Script(download, target, false,
                "https://example.invalid/releases", "KillerPDF", reopen: reopen, showReport: showReport);
            var start = new System.Diagnostics.ProcessStartInfo(
                Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                ImmutablePowerShell.Arguments(script))
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
            using var process = System.Diagnostics.Process.Start(start)!;
            var errors = process.StandardError.ReadToEndAsync();
            var output = process.StandardOutput.ReadToEndAsync();
            if (!process.WaitForExit(60_000))
            {
                process.Kill(true);
                Assert.Fail("The guard failure fixture did not finish: " + root);
            }
            string standardOutput = await output;
            string standardError = await errors;
            Assert.True(process.ExitCode == 1, standardOutput + standardError);
            Assert.Contains("Fixture guard unavailable", File.ReadAllText(download + ".recovery.txt"));
            string appCall = target + "|" + reopen;
            string reportCall = Path.Combine(Environment.SystemDirectory, "notepad.exe") + "|\"" + download + ".recovery.txt\"";
            Assert.Equal(showReport ? new[] { reportCall, appCall } : new[] { appCall }, File.ReadAllLines(calls));
            Assert.Equal("inert installed image", File.ReadAllText(target));
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    [Fact]
    public async System.Threading.Tasks.Task TheHelperTakesTheWholePublisherNameAndNothingLess()
    {
        // The .NET host is signed in the file itself, so it stands in for a signed release.
        string signed = Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location)!, "coreclr.dll");
        var (valid, name, thumbprint) = CodeSignature.GetSignerInfo(signed);
        Assert.True(valid && name.Length > 2, signed);
        string Ask(string publisher) => "[Console]::Out.WriteLine([KillerUpdateGuard]::Publisher('" + signed.Replace("'", "''") + "','"
            + thumbprint + "','" + publisher.Replace("'", "''") + "'))\n";
        string script = UpdateImagePublication.Guard + "\n" + Ask(name) + Ask(name[1..]) + Ask("CN=" + name);
        var start = new System.Diagnostics.ProcessStartInfo(
            Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"), ImmutablePowerShell.Arguments(script))
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
        using var process = System.Diagnostics.Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEndAsync();
        if (!process.WaitForExit(60_000)) { process.Kill(true); Assert.Fail("The guard check did not finish."); }
        Assert.True(await output == string.Join(Environment.NewLine, "True", "False", "False", ""), await output + await errors);
    }

    // Windows refuses a command line over 32767 characters, and then nothing starts. The helper is started here the way the
    // app starts it, whole, and stops itself because the download isn't the file that was checked.
    [Fact]
    public void TheHelperStartsWithItsWholeScriptOnTheCommandLine()
    {
        string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "killerpdf-helper-start-" + Guid.NewGuid().ToString("N"), new string('d', 80))).FullName;
        try
        {
            string target = Path.Combine(root, "KillerPDF.exe"), download = Path.Combine(root, "KillerPDF_update_" + Guid.NewGuid().ToString("N") + ".exe");
            File.WriteAllText(target, "inert installed image");
            File.WriteAllText(download, "another file");
            UpdateImagePublication.RememberVerified(download, new string('A', 64), new string('B', 40));
            string script = "$ErrorActionPreference = 'Stop'\n"
                + TrustedUpdate.Wait(int.MaxValue, DateTime.UtcNow.Ticks, UpdateService.NotClosed(download + ".recovery.txt")) + "\n"
                + UpdateImagePublication.Script(download, target, false, UpdateService.ReleasesUrl, "KillerPDF", "2.0.2", "HKCU", UpdateService.RelaunchArgument);
            using var helper = System.Diagnostics.Process.Start(UpdateService.HelperStart(script))!;
            Assert.True(helper.WaitForExit(60_000), "The helper did not finish.");
            string report = File.ReadAllText(download + ".recovery.txt");
            Assert.True(helper.ExitCode == 1 && report.Contains("The download no longer matches its verified SHA-256.", StringComparison.Ordinal), helper.ExitCode + " " + report);
            Assert.Equal("inert installed image", File.ReadAllText(target));
        }
        finally { Directory.Delete(Path.GetDirectoryName(root)!, recursive: true); }
    }

    // The signer comes from the check Windows made, never from a second look at the file. The file is a plain one until just
    // before the check, so a signer read ahead of it would be nobody.
    [Fact]
    public void TheHelperTakesTheSignerFromTheCheckItself()
    {
        string signed = Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location)!, "coreclr.dll");
        var (valid, name, thumbprint) = CodeSignature.GetSignerInfo(signed);
        Assert.True(valid, signed);
        string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "killerpdf-guard-signer-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            string file = Path.Combine(root, "app.dll");
            File.WriteAllText(file, "a plain file");
            string script = "$ErrorActionPreference = 'Stop'\n" + UpdateImagePublication.Guard + "\n$thumb = ''; $subject = ''\n"
                + "$valid = [KillerUpdateGuard]::Signature('" + file.Replace("'", "''") + "', [ref]$thumb, [ref]$subject, [Action]{ [IO.File]::Copy('"
                + signed.Replace("'", "''") + "', '" + file.Replace("'", "''") + "', $true) })\n[Console]::Out.Write([string]$valid + '|' + $thumb + '|' + $subject)\n";
            Assert.Equal("True|" + thumbprint + "|" + name, RunHelper(script, []));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    // Windows allows two variables whose names differ only by case, and .NET Framework's list of them, which the helper runs
    // on, does not. The app stayed closed after the update.
    [Fact]
    public void TheHelperReopensTheAppWhenTwoVariablesDifferOnlyByCase()
    {
        string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "killerpdf-guard-names-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            string app = Path.Combine(root, "app.cmd"), opened = Path.Combine(root, "opened.txt");
            File.WriteAllText(app, "@set > \"" + opened + ".part\"\r\n@move \"" + opened + ".part\" \"" + opened + "\" > nul\r\n");
            string script = "$ErrorActionPreference = 'Stop'\n" + UpdateImagePublication.Guard + "\n$env:KillerOriginalPSModulePath = 'the user''s'\n$env:PSModulePath = 'the helper''s'\n"
                + "[KillerUpdateGuard]::Launch('" + app.Replace("'", "''") + "', '', $false)\n[Console]::Out.Write($env:PSModulePath)\n";
            Assert.Equal("the helper's", RunHelper(script, ["KILLER_CASE=upper", "killer_case=lower"]));
            for (int wait = 0; wait < 200 && !File.Exists(opened); wait++) System.Threading.Thread.Sleep(50);
            string[] got = File.ReadAllLines(opened);
            Assert.Contains("KILLER_CASE=upper", got);
            Assert.Contains("killer_case=lower", got);
            Assert.Contains("PSModulePath=the user's", got);
            Assert.DoesNotContain(got, line => line.StartsWith("KillerOriginalPSModulePath=", StringComparison.OrdinalIgnoreCase));
        }
        finally { DeleteWhenFree(root); }
    }

    // What the helper opened still has the helper's output files open for a moment.
    private static string Read(string file)
    {
        using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        return reader.ReadToEnd();
    }

    /// <summary>The stand-in for the app can still be closing, with a file of the folder open.</summary>
    private static void DeleteWhenFree(string folder)
    {
        for (int tries = 0; Directory.Exists(folder); tries++)
            try { Directory.Delete(folder, recursive: true); }
            catch (IOException) when (tries < 100) { System.Threading.Thread.Sleep(50); }
    }

    /// <summary>Runs a helper script and gives what it wrote. The extra variables are set by a small launcher script, because
    /// .NET can't start a program with two names that differ only by case.</summary>
    private static string RunHelper(string script, string[] variables)
    {
        string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "killerpdf-guard-run-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            string file = Path.Combine(root, "helper.ps1"), said = Path.Combine(root, "said.txt"), failed = Path.Combine(root, "failed.txt");
            File.WriteAllText(file, script, new System.Text.UTF8Encoding(true));
            string powershell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            VariableStart.Run("\"" + Path.Combine(Environment.SystemDirectory, "cmd.exe") + "\" /d /s /c \"\"" + powershell
                + "\" -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + file + "\" > \"" + said + "\" 2> \"" + failed + "\"\"", variables);
            string errors = Read(failed);
            return errors.Length > 0 ? errors : Read(said);
        }
        finally { DeleteWhenFree(root); }
    }

    private static string HelperScript(bool elevated)
    {
        string path = Path.Combine(Path.GetTempPath(), "KillerPDF.Tests", "guard", Guid.NewGuid().ToString("N") + ".exe");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        UpdateImagePublication.RememberVerified(path, new string('A', 64), new string('B', 40));
        try
        {
            return UpdateImagePublication.Script(path, @"C:\Apps\KillerPDF.exe", elevated,
                "https://example.invalid/releases", "KillerPDF", originalHash: new string('C', 64));
        }
        finally { if (File.Exists(path + ".recovery.txt")) File.Delete(path + ".recovery.txt"); }
    }

    [Fact]
    public void PerUserHelperReopensTheAppWhenItsGuardCannotCompile()
    {
        // An antivirus or locked-down PowerShell can refuse Add-Type. The per-user helper runs as
        // the same user as the app, so it falls back to a plain start of the installed copy.
        string script = HelperScript(elevated: false);
        int guard = script.IndexOf("if (-not ('KillerUpdateGuard' -as [type]))", StringComparison.Ordinal);
        int wrapper = script.LastIndexOf("try {", guard, StringComparison.Ordinal);
        int fallback = script.IndexOf("Start-Process -FilePath $plan.Target", guard, StringComparison.Ordinal);
        Assert.True(guard > 0, "The guard is emitted.");
        Assert.True(wrapper >= 0 && script.IndexOf("$plan = ", StringComparison.Ordinal) < wrapper,
            "The guard is wrapped after the plan exists.");
        Assert.True(fallback > guard, "A guard failure starts the installed copy.");
        Assert.True(fallback < script.IndexOf("Invoke-UpdateImagePublication $plan $ops", StringComparison.Ordinal),
            "The fallback belongs to the guard, not to the publication.");
    }

    [Fact]
    public void ElevatedHelperKeepsItsGuardUnwrapped()
    {
        // The elevated helper must never start the app as administrator, so it gets no plain fallback.
        Assert.DoesNotContain("Start-Process -FilePath $plan.Target", HelperScript(elevated: true));
    }

    [Fact]
    public void RelaunchTaskAndSweepCarryTheAppPrefix()
    {
        // Every Killer app shares the KillerUpdate- stem, so the sweep must never match another app's task.
        string prefix = UpdateImagePublication.TaskPrefix(AppInfo.DisplayName);
        Assert.Equal("KillerUpdate-KillerPDF-", prefix);
        string script = HelperScript(elevated: false);
        Assert.Contains("$name = '" + prefix + "' + [Guid]", script);
        Assert.Contains("$old.Name -notlike '" + prefix + "*'", script);
        Assert.DoesNotContain("'KillerUpdate-*'", script);
        Assert.DoesNotContain("__KILLER_TASK_PREFIX__", script);
    }

    [Fact]
    public void FailedListingStillAcceptsAFullTypedPath()
    {
        Assert.True(PickerAcceptRule.CanAccept(false, false, false, false, @"C:\Data\x.txt"));
        Assert.False(PickerAcceptRule.CanAccept(false, false, false, false, "x.txt"));
        Assert.False(PickerAcceptRule.CanAccept(true, false, false, false, @"C:\Data\x.txt"));
        Assert.False(PickerAcceptRule.CanAccept(false, false, false, true, @"C:\Data"));
    }

    [Fact]
    public void MarkedShortcutHintHidesInAnyLanguage()
    {
        var converter = new KillerFamily.Layout.TooltipTextConverter();
        foreach (var (text, bare) in new[] { (KillerFamily.Layout.ShortcutHints.WithHint("Today", "T"), "Today"),
                                             (KillerFamily.Layout.ShortcutHints.WithHint("Duplizieren", "Strg+D"), "Duplizieren") })
            Assert.Equal(bare, converter.Convert(text, typeof(string), false, System.Globalization.CultureInfo.InvariantCulture));
    }
}
