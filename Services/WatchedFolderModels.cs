using KillerPdf.Engine.Documents;

namespace KillerPDF.Services;

public sealed record WatchedFolderOptions(string InputFolder, string OutputFolder,
    string FilePattern, string MacroJson, bool PauseOnError = false);

public sealed record WatchedFolderReadinessIssue(int StepIndex, IReadOnlyList<string> MissingOcrLanguages);

public sealed record WatchedFolderStepIssue(int StepIndex, PdfMacroOperation Operation);

public enum WatchedFolderJobStatus { Waiting, Processing, Completed, Failed }

public sealed record WatchedFolderJob(Guid Id, string InputPath, string OutputPath,
    WatchedFolderJobStatus Status, int Attempts, string? ErrorCode)
{
    public int? FailedStepIndex { get; init; }
    public PdfMacroOperation? FailedOperation { get; init; }
    /// <summary>The characters no font here has, which the file shows as question marks. Null when there are none.</summary>
    public string? MissingCharacters { get; init; }
}

public sealed record WatchedFolderSnapshot(WatchedFolderOptions? Options, bool IsPaused,
    IReadOnlyList<WatchedFolderJob> Jobs, string? ErrorCode);
