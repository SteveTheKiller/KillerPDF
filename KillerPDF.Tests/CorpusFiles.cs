using System.IO;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>The real PDFs some tests read, from a checkout of KillerPDF-Corpus. It is looked for beside this repository,
/// or where the environment variable KILLERPDF_CORPUS says it is.</summary>
internal static class CorpusFiles
{
    internal static readonly string Folder = Path.Combine(
        Environment.GetEnvironmentVariable("KILLERPDF_CORPUS") is { Length: > 0 } named ? named : Path.Combine(Repository(), "..", "KillerPDF-Corpus"), "corpus");

    internal static string Find(params string[] parts) => Path.GetFullPath(Path.Combine([Folder, .. parts]));

    /// <summary>Why a test can't run, or null when the file or folder it needs is there.</summary>
    internal static string? Missing(string[] parts) => Path.Exists(Find(parts)) ? null
        : "Not in the corpus: " + Find(parts) + ". Put KillerPDF-Corpus beside this repository, or set KILLERPDF_CORPUS to its folder.";

    private static string Repository()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "KillerPDF.csproj"))) directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("KillerPDF repo root");
    }
}

/// <summary>A test that reads this corpus file. Without it the test is skipped with the reason, never passed.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class CorpusFactAttribute : FactAttribute
{
    public CorpusFactAttribute(params string[] parts) => Skip = CorpusFiles.Missing(parts);
}

/// <summary>The same for a test of several files in this corpus folder. A single file missing from it fails the test.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class CorpusTheoryAttribute : TheoryAttribute
{
    public CorpusTheoryAttribute(params string[] parts) => Skip = CorpusFiles.Missing(parts);
}
