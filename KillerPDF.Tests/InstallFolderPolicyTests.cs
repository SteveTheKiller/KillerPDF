using System.IO;
using KillerLauncher;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>
/// The update handoff (issue 577). Just before it starts the installer, the running app tests whether
/// it can write its own folder by creating a probe file there with delete-on-close. A virus scanner
/// that opens the new file keeps it listed after the app closes it, so the installer's walk of the
/// installed folder met a file the manifest does not name and refused the folder.
/// </summary>
public sealed class InstallFolderPolicyTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("kp-install-folder").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Folder(string name, params string[] files)
    {
        string folder = Path.Combine(_root, name);
        Directory.CreateDirectory(folder);
        foreach (string file in files)
        {
            string path = Path.Combine(folder, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, name + ":" + file);
        }
        return folder;
    }

    private static readonly HashSet<string> Listed = new(StringComparer.OrdinalIgnoreCase)
        { "KillerPDF.App.exe", "KillerPdf.Engine.dll" };

    // One such file made every update stop with "The requested installation folder is invalid" (issue 577).
    [Fact]
    public void FilesSetupDoesNotKnowAreFoundByName()
    {
        string folder = Folder("old", "KillerPDF.App.exe", "KillerPdf.Engine.dll", "payload.manifest", "notes.txt",
            @"mine\plan.pdf", ".kp_write_7c9e6679742540de944be07fc1f90ae7.tmp");
        Directory.CreateDirectory(Path.Combine(folder, "empty"));

        IReadOnlyList<string> unlisted = InstallFolderPolicy.UnlistedFiles(folder, Listed, "payload.manifest", out string? linked);

        Assert.Null(linked);
        Assert.Equal(["mine/plan.pdf", "notes.txt"], unlisted.Order(StringComparer.Ordinal));
    }

    // 1.7 was one file with no list, and an uninstall leaves the user's own files behind without one.
    [Theory]
    [InlineData("KillerPDF.exe", "pdf-file.ico")]
    [InlineData("KillerPDF.exe", "pdf-file.ico", "epub-file.ico", "djvu-file.ico")]
    [InlineData("KillerPDF.exe", "pdf-file.ico", "notes.txt")]
    [InlineData("notes.txt")]
    public void TheDefaultFolderIsTakenWithoutAList(params string[] files)
    {
        string folder = Folder("KillerPDF", files);

        ICollection<string>? listed = InstallFolderPolicy.ListedWithoutManifest(folder, "KillerPDF.App.exe", folder.ToUpperInvariant());

        Assert.NotNull(listed);
        Assert.Equal(files.Where(file => file == "notes.txt"),
            InstallFolderPolicy.UnlistedFiles(folder, listed, "payload.manifest", out _));
    }

    [Fact]
    public void AnyOtherFolderIsNotTakenWithoutAList()
        => Assert.Null(InstallFolderPolicy.ListedWithoutManifest(Folder("mine", "KillerPDF.exe", "notes.txt"),
            "KillerPDF.App.exe", Path.Combine(_root, "KillerPDF")));

    [Fact]
    public void ALinkInsideTheFolderIsNamedAndNotFollowed()
    {
        string folder = Folder("old", "KillerPDF.App.exe");
        string target = Folder("elsewhere", "secret.txt");
        Junction(Path.Combine(folder, "link"), target);

        IReadOnlyList<string> unlisted = InstallFolderPolicy.UnlistedFiles(folder, Listed, "payload.manifest", out string? linked);
        Directory.Delete(Path.Combine(folder, "link"));

        Assert.Equal(Path.Combine(folder, "link"), linked);
        Assert.Empty(unlisted);
    }

    [Fact]
    public void APerUserUpdateKeepsThemWhereTheyWere()
    {
        string old = Folder("old", "KillerPDF.App.exe", "notes.txt", @"mine\plan.pdf");
        string staging = Folder("staging", "KillerPDF.App.exe");

        InstallFolderPolicy.KeepFiles(old, staging, ["notes.txt", "mine/plan.pdf"], "KillerPDF.App.exe", machine: false);

        Assert.Equal("old:notes.txt", File.ReadAllText(Path.Combine(staging, "notes.txt")));
        Assert.Equal(@"old:mine\plan.pdf", File.ReadAllText(Path.Combine(staging, "mine", "plan.pdf")));
        Assert.True(File.Exists(Path.Combine(old, "notes.txt")));   // a failed install puts the old folder back whole
    }

    // A file an ordinary user could once put beside the program must not end up where a protected copy loads it.
    [Fact]
    public void AnAllUsersUpdateKeepsThemInAFolderOfTheirOwn()
    {
        string old = Folder("old", "version.dll", @"Kept files\notes.txt");
        string staging = Folder("staging", "KillerPDF.App.exe");

        InstallFolderPolicy.KeepFiles(old, staging, ["version.dll", "Kept files/notes.txt"], "KillerPDF.App.exe", machine: true);

        Assert.False(File.Exists(Path.Combine(staging, "version.dll")));
        Assert.True(File.Exists(Path.Combine(staging, "Kept files", "version.dll")));
        Assert.True(File.Exists(Path.Combine(staging, "Kept files", "notes.txt")));
    }

    // The folder lists the newer file first or last, and either way the older one keeps its name. A just-me update puts
    // only an old command file or program there.
    [Theory]
    [InlineData(true, "notes.txt", "notes (2).txt", false)]
    [InlineData(true, "notes.txt", "notes (2).txt", true)]
    [InlineData(true, "mine/plan.pdf", "mine/plan (2).pdf", false)]
    [InlineData(true, "LICENSE", "LICENSE (2)", false)]
    [InlineData(false, "KillerPDF.cmd", "KillerPDF (2).cmd", false)]
    [InlineData(false, "KillerPDF.exe", "KillerPDF (2).exe", true)]
    public void AFileKeptEarlierStaysBesideANewerOneWithItsName(bool machine, string name, string second, bool keptFirst)
    {
        string old = Folder("old", name.Replace('/', '\\'), @"Kept files\" + name.Replace('/', '\\'));
        string staging = Folder("staging", "KillerPDF.App.exe");
        string[] files = keptFirst ? ["Kept files/" + name, name] : [name, "Kept files/" + name];

        InstallFolderPolicy.KeepFiles(old, staging, files, "KillerPDF.App.exe", machine);

        Assert.Equal(@"old:Kept files\" + name.Replace('/', '\\'), File.ReadAllText(Path.Combine(staging, "Kept files", name)));
        Assert.Equal("old:" + name.Replace('/', '\\'), File.ReadAllText(Path.Combine(staging, "Kept files", second)));
    }

    [Fact]
    public void EveryUpdateKeepsOneMoreOfThem()
    {
        string old = Folder("old", "notes.txt", @"Kept files\notes.txt", @"Kept files\notes (2).txt");
        string staging = Folder("staging", "KillerPDF.App.exe");

        InstallFolderPolicy.KeepFiles(old, staging, ["notes.txt", "Kept files/notes.txt", "Kept files/notes (2).txt"],
            "KillerPDF.App.exe", machine: true);

        Assert.Equal(["notes (2).txt", "notes (3).txt", "notes.txt"],
            Directory.GetFiles(Path.Combine(staging, "Kept files")).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal("old:notes.txt", File.ReadAllText(Path.Combine(staging, "Kept files", "notes (3).txt")));
    }

    // With a damaged file list every old KillerPDF file counts as unlisted, and none may come back.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ANewKillerPdfFileWinsOverAnOldOneWithItsName(bool machine)
    {
        string old = Folder("old", "openjp2.dll");
        string staging = Folder("staging", "openjp2.dll");

        InstallFolderPolicy.KeepFiles(old, staging, ["openjp2.dll"], "KillerPDF.App.exe", machine);

        Assert.Equal("staging:openjp2.dll", File.ReadAllText(Path.Combine(staging, "openjp2.dll")));
        Assert.False(Directory.Exists(Path.Combine(staging, "Kept files")));
    }

    // Registration writes its own KillerPDF.cmd, so only one with other text is the user's.
    [Theory]
    [InlineData("@\"%~dp0KillerPDF.App.exe\" %*\r\n@exit /b %ERRORLEVEL%\r\n", false)]
    [InlineData("my own script", true)]
    public void OnlyAChangedCommandFileIsKept(string text, bool kept)
    {
        string old = Folder("old");
        File.WriteAllText(Path.Combine(old, "KillerPDF.cmd"), text);
        string staging = Folder("staging", "KillerPDF.App.exe");

        InstallFolderPolicy.KeepFiles(old, staging, ["KillerPDF.cmd"], "KillerPDF.App.exe", machine: false);

        Assert.False(File.Exists(Path.Combine(staging, "KillerPDF.cmd")));
        Assert.Equal(kept, File.Exists(Path.Combine(staging, "Kept files", "KillerPDF.cmd")));
    }

    private static void Junction(string link, string target)
    {
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe",
            $"/c mklink /J \"{link}\" \"{target}\"") { CreateNoWindow = true, RedirectStandardOutput = true })!;
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    // The exact names 1.9.11, 2.0.0 and later copies create: UpdateService.CanWriteTo and
    // UpdateService.Extras.CanCreateFileIn, each a "N" format Guid.
    [Theory]
    [InlineData(".upd_write_0f8fad5bd9cb469fa16570867728950e.tmp")]
    [InlineData(".kp_write_7c9e6679742540de944be07fc1f90ae7.tmp")]
    [InlineData(".UPD_WRITE_0F8FAD5BD9CB469FA16570867728950E.TMP")]
    public void TheAppsOwnWriteProbeDoesNotMakeTheFolderForeign(string name)
        => Assert.True(InstallFolderPolicy.IsUpdateWriteProbe(name));

    // Anything else unlisted is someone's file, so an install keeps it.
    [Theory]
    [InlineData("notes.txt")]
    [InlineData(".upd_write_.tmp")]
    [InlineData(".upd_write_0f8fad5bd9cb469fa16570867728950.tmp")]
    [InlineData(".upd_write_0f8fad5bd9cb469fa16570867728950ex.tmp")]
    [InlineData(".upd_write_0f8fad5b-d9cb-469f-a165-70867728950e.tmp")]
    [InlineData(".upd_write_zf8fad5bd9cb469fa16570867728950e.tmp")]
    [InlineData(".upd_write_0f8fad5bd9cb469fa16570867728950e.tmp.exe")]
    [InlineData("sub/.upd_write_0f8fad5bd9cb469fa16570867728950e.tmp")]
    [InlineData(".other_write_0f8fad5bd9cb469fa16570867728950e.tmp")]
    [InlineData("")]
    public void AnyOtherUnlistedNameIsSomeonesFile(string name)
        => Assert.False(InstallFolderPolicy.IsUpdateWriteProbe(name));
}
