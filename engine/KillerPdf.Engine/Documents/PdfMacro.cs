using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace KillerPdf.Engine.Documents;

/// <summary>A reusable ordered list of supported PDF operations.</summary>
public sealed partial record PdfMacro
{
    private static readonly PdfMacroJsonContext CompactJson = new(JsonOptions(false));
    private static readonly PdfMacroJsonContext IndentedJson = new(JsonOptions(true));

    /// <summary>Creates one editable built-in workflow without executable code.</summary>
    public static PdfMacro CreateStarter(PdfMacroStarterKind kind) => kind switch
    {
        PdfMacroStarterKind.Archival => new("Archival", [
            new(PdfMacroOperation.Ocr),
            new(PdfMacroOperation.Validate),
            new(PdfMacroOperation.Save)]),
        PdfMacroStarterKind.Sharing => new("Sharing", [
            new(PdfMacroOperation.Optimize),
            new(PdfMacroOperation.Flatten),
            new(PdfMacroOperation.Validate),
            new(PdfMacroOperation.Save)]),
        PdfMacroStarterKind.Scanning => new("Scanning", [
            new(PdfMacroOperation.Ocr),
            new(PdfMacroOperation.Optimize),
            new(PdfMacroOperation.Save)]),
        PdfMacroStarterKind.Privacy => new("Privacy", [
            new(PdfMacroOperation.Redact),
            new(PdfMacroOperation.Flatten),
            new(PdfMacroOperation.Validate),
            new(PdfMacroOperation.Save)]),
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    /// <summary>Creates a named macro.</summary>
    public PdfMacro(string name, IEnumerable<PdfMacroStep> steps)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A macro name is required.", nameof(name));
        ArgumentNullException.ThrowIfNull(steps);
        PdfMacroStep[] values = [.. steps];
        if (values.Length == 0) throw new ArgumentException("A macro requires at least one step.", nameof(steps));
        if (values.Any(step => !Enum.IsDefined(step.Operation)))
            throw new ArgumentException("A macro contains an unsupported operation.", nameof(steps));
        Name = name;
        Steps = Array.AsReadOnly(values);
    }

    /// <summary>Gets the macro name.</summary>
    public string Name { get; }
    /// <summary>Gets the ordered operation steps.</summary>
    public IReadOnlyList<PdfMacroStep> Steps { get; }

    /// <summary>Creates a data-free preview of steps, file names, and overwrite decisions.</summary>
    public PdfMacroPreview Preview(IEnumerable<PdfMacroPreviewFile> files,
        PdfMacroOverwriteBehavior overwriteBehavior = PdfMacroOverwriteBehavior.Error)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (!Enum.IsDefined(overwriteBehavior))
            throw new ArgumentOutOfRangeException(nameof(overwriteBehavior));
        PdfMacroPreviewFile[] planned = [.. files];
        if (planned.Any(file => string.IsNullOrWhiteSpace(file.InputName)
            || string.IsNullOrWhiteSpace(file.OutputName)))
            throw new ArgumentException("Macro preview file names cannot be empty.", nameof(files));
        if (planned.Select(file => file.OutputName)
            .Distinct(StringComparer.OrdinalIgnoreCase).Count() != planned.Length)
            throw new ArgumentException("Macro preview output names must be unique.", nameof(files));
        PdfMacroPreviewFile[] selected = overwriteBehavior == PdfMacroOverwriteBehavior.Skip
            ? [.. planned.Where(file => !file.OutputExists)] : planned;
        bool canRun = overwriteBehavior != PdfMacroOverwriteBehavior.Error
            || planned.All(file => !file.OutputExists);
        return new PdfMacroPreview(Name,
            Array.AsReadOnly(Steps.Select(Copy).ToArray()),
            Array.AsReadOnly(planned), Array.AsReadOnly(selected),
            overwriteBehavior, canRun);
    }

    /// <summary>Returns an independently named copy of this macro.</summary>
    public PdfMacro Duplicate(string name) => new(name, Steps.Select(Copy));

    /// <summary>Returns a copy with one step moved to a new position.</summary>
    public PdfMacro MoveStep(int fromIndex, int toIndex)
    {
        if ((uint)fromIndex >= (uint)Steps.Count)
            throw new ArgumentOutOfRangeException(nameof(fromIndex));
        if ((uint)toIndex >= (uint)Steps.Count)
            throw new ArgumentOutOfRangeException(nameof(toIndex));
        PdfMacroStep[] reordered = [.. Steps.Select(Copy)];
        PdfMacroStep moved = reordered[fromIndex];
        if (fromIndex < toIndex)
            Array.Copy(reordered, fromIndex + 1, reordered, fromIndex, toIndex - fromIndex);
        else if (fromIndex > toIndex)
            Array.Copy(reordered, toIndex, reordered, toIndex + 1, fromIndex - toIndex);
        reordered[toIndex] = moved;
        return new PdfMacro(Name, reordered);
    }

    /// <summary>Returns a copy with a step inserted at the requested position.</summary>
    public PdfMacro InsertStep(int index, PdfMacroStep step)
    {
        if ((uint)index > (uint)Steps.Count)
            throw new ArgumentOutOfRangeException(nameof(index));
        ArgumentNullException.ThrowIfNull(step);
        var changed = Steps.Select(Copy).ToList();
        changed.Insert(index, Copy(step));
        return new PdfMacro(Name, changed);
    }

    /// <summary>Returns a copy with one step replaced.</summary>
    public PdfMacro ReplaceStep(int index, PdfMacroStep step)
    {
        if ((uint)index >= (uint)Steps.Count)
            throw new ArgumentOutOfRangeException(nameof(index));
        ArgumentNullException.ThrowIfNull(step);
        PdfMacroStep[] changed = [.. Steps.Select(Copy)];
        changed[index] = Copy(step);
        return new PdfMacro(Name, changed);
    }

    /// <summary>Returns a copy with one step removed.</summary>
    public PdfMacro RemoveStep(int index)
    {
        if ((uint)index >= (uint)Steps.Count)
            throw new ArgumentOutOfRangeException(nameof(index));
        if (Steps.Count == 1)
            throw new InvalidOperationException("A macro requires at least one step.");
        return new PdfMacro(Name, Steps.Where((_, itemIndex) => itemIndex != index)
            .Select(Copy));
    }

    /// <summary>Serializes the macro without executable code or external actions.</summary>
    public string ToJson(bool indented = false) => JsonSerializer.Serialize(
        new PdfMacroFile(1, Name, [.. Steps.Select(step => new PdfMacroStepFile(
            step.Operation, step.Settings is null ? null
                : new Dictionary<string, string>(step.Settings, StringComparer.Ordinal)))]),
        indented ? IndentedJson.PdfMacroFile : CompactJson.PdfMacroFile);

    /// <summary>Reads and validates a serialized macro.</summary>
    public static PdfMacro FromJson(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        PdfMacroFile file = JsonSerializer.Deserialize(json, CompactJson.PdfMacroFile)
            ?? throw new JsonException("The macro file is empty.");
        if (file.Version != 1)
            throw new NotSupportedException(
                $"Macro file version {file.Version} is not supported.");
        return new PdfMacro(file.Name, (file.Steps
            ?? throw new JsonException("The macro file has no steps."))
            .Select(step => new PdfMacroStep(step.Operation,
                step.Settings is null ? null
                    : new Dictionary<string, string>(step.Settings, StringComparer.Ordinal))));
    }

    private static PdfMacroStep Copy(PdfMacroStep step) => new(step.Operation,
        step.Settings is null ? null
            : new Dictionary<string, string>(step.Settings, StringComparer.Ordinal));

    private static JsonSerializerOptions JsonOptions(bool indented)
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            WriteIndented = indented
        };
        options.Converters.Add(
            new JsonStringEnumConverter<PdfMacroOperation>(JsonNamingPolicy.CamelCase));
        return options;
    }

    private sealed record PdfMacroFile(int Version, string Name, PdfMacroStepFile[]? Steps);
    private sealed record PdfMacroStepFile(
        PdfMacroOperation Operation, Dictionary<string, string>? Settings);

    [JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true)]
    [JsonSerializable(typeof(PdfMacroFile))]
    private sealed partial class PdfMacroJsonContext : JsonSerializerContext;
}

/// <summary>A built-in editable macro workflow.</summary>
public enum PdfMacroStarterKind
{
    /// <summary>Recognize, validate, and save archival documents.</summary>
    Archival,
    /// <summary>Optimize and flatten a validated sharing copy.</summary>
    Sharing,
    /// <summary>Recognize and optimize scanned documents.</summary>
    Scanning,
    /// <summary>Redact and flatten a validated privacy copy.</summary>
    Privacy
}

/// <summary>One configured operation in a PDF macro.</summary>
public sealed record PdfMacroStep(PdfMacroOperation Operation,
    IReadOnlyDictionary<string, string>? Settings = null);

/// <summary>One input and planned output shown before a macro run.</summary>
public sealed record PdfMacroPreviewFile(
    string InputName, string OutputName, bool OutputExists = false);

/// <summary>A data-free macro execution preview.</summary>
public sealed record PdfMacroPreview(string Name, IReadOnlyList<PdfMacroStep> Steps,
    IReadOnlyList<PdfMacroPreviewFile> Files,
    IReadOnlyList<PdfMacroPreviewFile> FilesToProcess,
    PdfMacroOverwriteBehavior OverwriteBehavior, bool CanRun);

/// <summary>How a macro handles output files that already exist.</summary>
public enum PdfMacroOverwriteBehavior
{
    /// <summary>Block the run until collisions are resolved.</summary>
    Error,
    /// <summary>Skip inputs whose output already exists.</summary>
    Skip,
    /// <summary>Allow replacement of existing outputs.</summary>
    Replace
}

/// <summary>The fixed set of operations accepted by the macro model.</summary>
public enum PdfMacroOperation
{
    /// <summary>Recognize page text.</summary>
    Ocr,
    /// <summary>Optimize document storage.</summary>
    Optimize,
    /// <summary>Convert document colors.</summary>
    ConvertColor,
    /// <summary>Resize pages.</summary>
    Resize,
    /// <summary>Apply redactions.</summary>
    Redact,
    /// <summary>Add a watermark.</summary>
    Watermark,
    /// <summary>Add page numbers.</summary>
    NumberPages,
    /// <summary>Generate documents from a reusable data mapping.</summary>
    DataMerge,
    /// <summary>Inspect bookmark, link, and action navigation.</summary>
    AuditNavigation,
    /// <summary>Remove links whose URI schemes are unsafe or invalid.</summary>
    RemoveUnsafeLinks,
    /// <summary>Inspect embedded-file safety and integrity.</summary>
    AuditAttachments,
    /// <summary>Remove document-level and page-placed attachments.</summary>
    RemoveAttachments,
    /// <summary>Arrange source pages on output sheets using an N-up preset.</summary>
    ImposeNUp,
    /// <summary>Generate reviewed bookmarks from detected headings.</summary>
    GenerateBookmarks,
    /// <summary>Generate clickable table-of-contents pages.</summary>
    GenerateTableOfContents,
    /// <summary>Flatten editable content.</summary>
    Flatten,
    /// <summary>Flatten PDF layers to an explicitly selected visible result.</summary>
    FlattenLayers,
    /// <summary>Edit PDF layer definitions and state.</summary>
    EditLayers,
    /// <summary>Edit PDF portfolio presentation and folder metadata.</summary>
    EditPortfolio,
    /// <summary>Validate the document.</summary>
    Validate,
    /// <summary>Export document content.</summary>
    Export,
    /// <summary>Rename the output.</summary>
    Rename,
    /// <summary>Save the result.</summary>
    Save,
    /// <summary>Remove links whose local or named destination cannot be resolved.</summary>
    RemoveUnresolvedLinks,
    /// <summary>Arrange source pages as duplex booklet signatures.</summary>
    ImposeBooklet,
    /// <summary>Replace the document's page-label ranges.</summary>
    SetPageLabels,
    /// <summary>Repeat one source page across imposed output sheets.</summary>
    ImposeStepAndRepeat,
    /// <summary>Arrange source pages into simplex cut stacks.</summary>
    ImposeCutStack,
    /// <summary>Arrange a caller-defined page sequence with explicit blanks.</summary>
    ImposeManualSequence,
    /// <summary>Tile one source page across overlapping poster sheets.</summary>
    ImposePoster,
    /// <summary>Edit embedded-file metadata without storing attachment payloads.</summary>
    EditAttachments
}

/// <summary>One contextual macro operation result and its values for later steps.</summary>
public sealed record PdfMacroOperationResult(ReadOnlyMemory<byte> Data,
    IReadOnlyDictionary<string, string>? Values = null)
{
    /// <summary>Gets additional files created without replacing the editable PDF.</summary>
    public IReadOnlyList<PdfMacroExport> Exports { get; init; } = [];
    /// <summary>Gets generated documents that replace this input for subsequent steps.</summary>
    public IReadOnlyList<PdfMacroOutput>? Outputs { get; init; }
    /// <summary>Gets a host-planned output file name supplied by an output operation.</summary>
    public string? OutputFileName { get; init; }
    /// <summary>Gets the characters no font had, which the pages this step made show as question marks.</summary>
    public IReadOnlyList<Rune> MissingCharacters { get; init; } = [];
}

/// <summary>Runs typed PDF macros with per-file isolation and cancellation.</summary>
public static class PdfMacroRunner
{
    /// <summary>Runs a macro and returns aggregate and per-file outcomes.</summary>
    public static PdfMacroRunReport RunReport(
        PdfMacro macro, IEnumerable<ReadOnlyMemory<byte>> inputs,
        Func<PdfMacroStep, ReadOnlyMemory<byte>, CancellationToken, ReadOnlyMemory<byte>> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ReadOnlyMemory<byte>[] supplied = [.. inputs];
        return new PdfMacroRunReport(supplied.Length,
            Run(macro, supplied, operation, cancellationToken));
    }

    /// <summary>
    /// Resumes an interrupted report, preserving completed outcomes and retrying a canceled file.
    /// </summary>
    public static PdfMacroRunReport ResumeReport(
        PdfMacro macro, IEnumerable<ReadOnlyMemory<byte>> inputs,
        PdfMacroRunReport previous,
        Func<PdfMacroStep, ReadOnlyMemory<byte>, CancellationToken, ReadOnlyMemory<byte>> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(previous);
        ReadOnlyMemory<byte>[] supplied = [.. inputs];
        if (previous.TotalInputCount != supplied.Length)
            throw new ArgumentException(
                "The previous macro report does not match the supplied input count.", nameof(previous));
        for (int index = 0; index < previous.Results.Count; index++)
            if (previous.Results[index].InputIndex != index
                || (previous.Results[index].WasCanceled && index != previous.Results.Count - 1))
                throw new ArgumentException(
                    "The previous macro report is not a contiguous resumable prefix.", nameof(previous));

        int startIndex = previous.Results.Count;
        var combined = previous.Results.ToList();
        if (combined.LastOrDefault()?.WasCanceled == true)
        {
            startIndex--;
            combined.RemoveAt(combined.Count - 1);
        }
        IReadOnlyList<PdfMacroFileResult> resumed = Run(
            macro, supplied.Skip(startIndex), operation, cancellationToken);
        combined.AddRange(resumed.Select(result => result with
        {
            InputIndex = result.InputIndex + startIndex
        }));
        return new PdfMacroRunReport(supplied.Length, combined);
    }

    /// <summary>Runs a macro against every input while preserving each source buffer.</summary>
    public static IReadOnlyList<PdfMacroFileResult> Run(
        PdfMacro macro, IEnumerable<ReadOnlyMemory<byte>> inputs,
        Func<PdfMacroStep, ReadOnlyMemory<byte>, CancellationToken, ReadOnlyMemory<byte>> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(macro);
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(operation);
        var results = new List<PdfMacroFileResult>();
        int index = 0;
        foreach (ReadOnlyMemory<byte> source in inputs)
        {
            if (cancellationToken.IsCancellationRequested) break;
            int? failedStepIndex = null;
            PdfMacroOperation? failedOperation = null;
            try
            {
                ReadOnlyMemory<byte> current = source.ToArray();
                foreach ((PdfMacroStep step, int stepIndex) in macro.Steps.Select(
                             (step, stepIndex) => (step, stepIndex)))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    failedStepIndex = stepIndex;
                    failedOperation = step.Operation;
                    current = operation(step, current, cancellationToken);
                }
                results.Add(new PdfMacroFileResult(index, Finish(source, current, out bool contentStays), null, false)
                {
                    RemovedContentStays = contentStays
                });
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                results.Add(new PdfMacroFileResult(index, null, null, true));
                break;
            }
            catch (Exception exception) when (exception is not OutOfMemoryException
                and not StackOverflowException and not AccessViolationException)
            {
                results.Add(new PdfMacroFileResult(index, null, exception.Message, false)
                {
                    FailedStepIndex = failedStepIndex,
                    FailedOperation = failedOperation
                });
            }
            index++;
        }
        return Array.AsReadOnly(results.ToArray());
    }

    /// <summary>
    /// Runs a macro with caller-supplied prompt values and values produced by earlier steps.
    /// A setting whose complete value is ${name} consumes the corresponding contextual value.
    /// </summary>
    public static PdfMacroRunReport RunContextualReport(
        PdfMacro macro, IEnumerable<ReadOnlyMemory<byte>> inputs,
        IReadOnlyDictionary<string, string>? initialValues,
        Func<PdfMacroStep, ReadOnlyMemory<byte>, IReadOnlyDictionary<string, string>,
            CancellationToken, PdfMacroOperationResult> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ReadOnlyMemory<byte>[] supplied = [.. inputs];
        return new PdfMacroRunReport(supplied.Length,
            RunContextual(macro, supplied, initialValues, operation, cancellationToken));
    }

    /// <summary>
    /// Resumes an interrupted contextual report, preserving completed outcomes and retrying
    /// a canceled file with a fresh per-file value context.
    /// </summary>
    public static PdfMacroRunReport ResumeContextualReport(
        PdfMacro macro, IEnumerable<ReadOnlyMemory<byte>> inputs,
        PdfMacroRunReport previous, IReadOnlyDictionary<string, string>? initialValues,
        Func<PdfMacroStep, ReadOnlyMemory<byte>, IReadOnlyDictionary<string, string>,
            CancellationToken, PdfMacroOperationResult> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(previous);
        ReadOnlyMemory<byte>[] supplied = [.. inputs];
        if (previous.TotalInputCount != supplied.Length)
            throw new ArgumentException(
                "The previous macro report does not match the supplied input count.",
                nameof(previous));
        for (int index = 0; index < previous.Results.Count; index++)
            if (previous.Results[index].InputIndex != index
                || (previous.Results[index].WasCanceled && index != previous.Results.Count - 1))
                throw new ArgumentException(
                    "The previous macro report is not a contiguous resumable prefix.",
                    nameof(previous));

        int startIndex = previous.Results.Count;
        var combined = previous.Results.ToList();
        if (combined.LastOrDefault()?.WasCanceled == true)
        {
            startIndex--;
            combined.RemoveAt(combined.Count - 1);
        }
        IReadOnlyList<PdfMacroFileResult> resumed = RunContextual(
            macro, supplied.Skip(startIndex), initialValues, operation, cancellationToken);
        combined.AddRange(resumed.Select(result => result with
        {
            InputIndex = result.InputIndex + startIndex
        }));
        return new PdfMacroRunReport(supplied.Length, combined);
    }

    /// <summary>
    /// Runs a macro with caller-supplied prompt values and values produced by earlier steps.
    /// A setting whose complete value is ${name} consumes the corresponding contextual value.
    /// </summary>
    public static IReadOnlyList<PdfMacroFileResult> RunContextual(
        PdfMacro macro, IEnumerable<ReadOnlyMemory<byte>> inputs,
        IReadOnlyDictionary<string, string>? initialValues,
        Func<PdfMacroStep, ReadOnlyMemory<byte>, IReadOnlyDictionary<string, string>,
            CancellationToken, PdfMacroOperationResult> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(macro);
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(operation);
        Dictionary<string, string> seed = CheckedValues(initialValues);
        var results = new List<PdfMacroFileResult>();
        int index = 0;
        foreach (ReadOnlyMemory<byte> source in inputs)
        {
            if (cancellationToken.IsCancellationRequested) break;
            int? failedStepIndex = null;
            PdfMacroOperation? failedOperation = null;
            try
            {
                ReadOnlyMemory<byte> current = source.ToArray();
                var values = new Dictionary<string, string>(seed, StringComparer.Ordinal);
                string? outputFileName = null;
                var exports = new List<PdfMacroExport>();
                Rune[] missing = [];
                foreach ((PdfMacroStep step, int stepIndex) in macro.Steps.Select(
                             (step, stepIndex) => (step, stepIndex)))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    failedStepIndex = stepIndex;
                    failedOperation = step.Operation;
                    PdfMacroStep resolved = ResolveSettings(step, values);
                    PdfMacroOperationResult result = operation(resolved, current,
                        new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(values),
                        cancellationToken)
                        ?? throw new InvalidOperationException(
                            "The macro operation returned no result.");
                    current = result.Data.ToArray();
                    exports.AddRange(result.Exports.Select(export => export with { Data = export.Data.ToArray() }));
                    if (result.OutputFileName is not null) outputFileName = result.OutputFileName;
                    missing = [.. missing.Union(result.MissingCharacters)];
                    foreach ((string name, string value) in CheckedValues(result.Values))
                        values[name] = value;
                    if (result.Outputs is not null)
                    {
                        IReadOnlyList<PdfMacroOutput> generated = ContinueOutputs(
                            macro, stepIndex, result.Outputs.Select(output => output with
                            { Exports = [.. exports, .. output.Exports], MissingCharacters = missing }).ToArray(), values, operation, cancellationToken);
                        generated = [.. generated.Select(output =>
                        {
                            if (!output.Succeeded) return output;
                            byte[] made = Finish(source, output.Data!.Value, out bool stays);
                            return output with { Data = made, RemovedContentStays = stays || output.RemovedContentStays };
                        })];
                        results.Add(new PdfMacroFileResult(index, null,
                            generated.Any(output => output.Error is not null)
                                ? "One or more generated documents failed." : null, false)
                        {
                            Outputs = generated
                        });
                        goto NextInput;
                    }
                }
                results.Add(new PdfMacroFileResult(index, Finish(source, current, out bool contentStays), null, false)
                {
                    RemovedContentStays = contentStays,
                    MissingCharacters = missing,
                    OutputFileName = outputFileName,
                    Exports = exports.AsReadOnly()
                });
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                results.Add(new PdfMacroFileResult(index, null, null, true));
                break;
            }
            catch (Exception exception) when (exception is not OutOfMemoryException
                and not StackOverflowException and not AccessViolationException)
            {
                results.Add(new PdfMacroFileResult(index, null, exception.Message, false)
                {
                    FailedStepIndex = failedStepIndex,
                    FailedOperation = failedOperation
                });
            }
            NextInput:
            index++;
        }
        return Array.AsReadOnly(results.ToArray());
    }

    // What the steps took out of the input leaves the finished file with them.
    private static byte[] Finish(ReadOnlyMemory<byte> source, ReadOnlyMemory<byte> made, out bool contentStays)
    {
        contentStays = Writing.PdfRevisionConsolidation.FinishEdit(source.ToArray(), made.ToArray(), null,
            out byte[] finished) == Writing.PdfRemovalOutcome.StillInside;
        return finished;
    }

    private static IReadOnlyList<PdfMacroOutput> ContinueOutputs(PdfMacro macro, int completedStep,
        IReadOnlyList<PdfMacroOutput> outputs, Dictionary<string, string> inheritedValues,
        Func<PdfMacroStep, ReadOnlyMemory<byte>, IReadOnlyDictionary<string, string>,
            CancellationToken, PdfMacroOperationResult> operation, CancellationToken token)
    {
        var completed = new List<PdfMacroOutput>();
        foreach (PdfMacroOutput output in outputs)
        {
            token.ThrowIfCancellationRequested();
            if (output.Error is not null || output.Data is null)
            {
                completed.Add(output with { Error = output.Error ?? "The generated document has no data.",
                    FailedStepIndex = completedStep, FailedOperation = macro.Steps[completedStep].Operation });
                continue;
            }
            var values = new Dictionary<string, string>(inheritedValues, StringComparer.Ordinal);
            foreach ((string name, string value) in CheckedValues(output.Values)) values[name] = value;
            if (output.OutputFileName is not null) values["macro.fileName"] = output.OutputFileName;
            if (completedStep + 1 == macro.Steps.Count)
            {
                completed.Add(output with { Data = output.Data.Value.ToArray() });
                continue;
            }
            var remaining = new PdfMacro(macro.Name, macro.Steps.Skip(completedStep + 1));
            PdfMacroFileResult result = RunContextual(remaining, [output.Data.Value], values,
                operation, token).Single();
            if (result.WasCanceled) throw new OperationCanceledException(token);
            if (result.Outputs is not null)
                completed.AddRange(result.Outputs.Select(child => child with
                {
                    Exports = [.. output.Exports, .. child.Exports],
                    MissingCharacters = [.. output.MissingCharacters.Union(child.MissingCharacters)],
                    FailedStepIndex = child.FailedStepIndex + completedStep + 1
                }));
            else completed.Add(output with
            {
                Data = result.Data,
                RemovedContentStays = result.RemovedContentStays,
                MissingCharacters = [.. output.MissingCharacters.Union(result.MissingCharacters)],
                Exports = [.. output.Exports, .. result.Exports],
                OutputFileName = result.OutputFileName ?? output.OutputFileName,
                Error = result.Error,
                FailedStepIndex = result.FailedStepIndex + completedStep + 1,
                FailedOperation = result.FailedOperation
            });
        }
        return Array.AsReadOnly(completed.ToArray());
    }

    private static PdfMacroStep ResolveSettings(PdfMacroStep step,
        Dictionary<string, string> values)
    {
        if (step.Settings is null) return step;
        var settings = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string name, string value) in step.Settings)
        {
            if (value.StartsWith("${", StringComparison.Ordinal) && value.EndsWith('}'))
            {
                string key = value[2..^1];
                if (key.Length == 0 || !values.TryGetValue(key, out string? resolved))
                    throw new KeyNotFoundException(
                        $"Macro value '{key}' is not available for setting '{name}'.");
                settings[name] = resolved;
            }
            else
            {
                settings[name] = value;
            }
        }
        return step with { Settings = settings };
    }

    private static Dictionary<string, string> CheckedValues(
        IReadOnlyDictionary<string, string>? supplied)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string name, string value) in supplied
            ?? new Dictionary<string, string>())
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 128
                || name.Any(character => !char.IsAsciiLetterOrDigit(character)
                    && character is not ('_' or '-' or '.')))
                throw new ArgumentException(
                    "Macro value names may contain only letters, numbers, underscores, hyphens, and periods.",
                    nameof(supplied));
            if (value is null || value.Length > 1_000_000)
                throw new ArgumentException(
                    "Macro values cannot be null or exceed 1,000,000 characters.",
                    nameof(supplied));
            result.Add(name, value);
        }
        return result;
    }
}

/// <summary>Aggregate and per-file outcomes from one macro batch.</summary>
public sealed partial record PdfMacroRunReport
{
    private static readonly PdfMacroRunReportJsonContext CompactJson = new(ReportOptions(false));
    private static readonly PdfMacroRunReportJsonContext IndentedJson = new(ReportOptions(true));

    /// <summary>Creates a report for a bounded input batch.</summary>
    public PdfMacroRunReport(int totalInputCount, IEnumerable<PdfMacroFileResult> results)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(totalInputCount);
        ArgumentNullException.ThrowIfNull(results);
        PdfMacroFileResult[] values = [.. results];
        if (values.Length > totalInputCount)
            throw new ArgumentException("Macro results exceed the input count.", nameof(results));
        TotalInputCount = totalInputCount;
        Results = Array.AsReadOnly(values);
    }

    /// <summary>Gets the number of supplied inputs.</summary>
    public int TotalInputCount { get; }
    /// <summary>Gets each attempted input result.</summary>
    public IReadOnlyList<PdfMacroFileResult> Results { get; }
    /// <summary>Gets the number of successful inputs.</summary>
    public int SucceededCount => Results.Count(result => result.Succeeded);
    /// <summary>Gets the number of failed inputs.</summary>
    public int FailedCount => Results.Count(result => result.Error is not null);
    /// <summary>Gets the number of canceled inputs.</summary>
    public int CanceledCount => Results.Count(result => result.WasCanceled);
    /// <summary>Gets the number of inputs not started after cancellation.</summary>
    public int UnprocessedCount => TotalInputCount - Results.Count;

    /// <summary>Exports stable batch outcomes without embedding document data.</summary>
    public string ToJson(bool indented = false)
    {
        var report = new ReportFile(1, TotalInputCount, SucceededCount, FailedCount,
            CanceledCount, UnprocessedCount, [.. Results.Select(result => new ResultFile(
                result.InputIndex, result.Succeeded, result.Error, result.WasCanceled,
                result.FailedStepIndex, result.FailedOperation, result.OutputFileName,
                result.Outputs?.Select(output => new OutputFile(output.RecordIndex,
                    output.OutputFileName, output.Succeeded, output.Error,
                    output.FailedStepIndex, output.FailedOperation)).ToArray()))]);
        return JsonSerializer.Serialize(report, indented
            ? IndentedJson.ReportFile : CompactJson.ReportFile);
    }

    /// <summary>Formats a readable summary without embedding document data.</summary>
    public string ToText()
    {
        var output = new StringBuilder()
            .Append("Macro run: ").Append(SucceededCount).Append(" succeeded, ")
            .Append(FailedCount).Append(" failed, ").Append(CanceledCount)
            .Append(" canceled, ").Append(UnprocessedCount).AppendLine(" not started");
        foreach (PdfMacroFileResult result in Results)
        {
            output.Append("Input ").Append(result.InputIndex + 1).Append(": ");
            if (result.Succeeded)
                output.AppendLine(result.OutputFileName is null ? "Succeeded"
                    : "Succeeded -> " + result.OutputFileName);
            else if (result.WasCanceled)
                output.AppendLine("Canceled");
            else
            {
                output.Append("Failed");
                if (result.FailedOperation is PdfMacroOperation operation)
                    output.Append(" at ").Append(operation);
                if (!string.IsNullOrWhiteSpace(result.Error))
                    output.Append(": ").Append(result.Error);
                output.AppendLine();
            }
            if (result.Outputs is not null)
                foreach (PdfMacroOutput generated in result.Outputs)
                {
                    output.Append("  ");
                    if (generated.RecordIndex is int record) output.Append("Record ").Append(record + 1).Append(": ");
                    output.Append(generated.OutputFileName ?? "Unnamed output").Append(": ");
                    if (generated.Succeeded) output.AppendLine("Succeeded");
                    else
                    {
                        output.Append("Failed");
                        if (generated.FailedOperation is PdfMacroOperation operation) output.Append(" at ").Append(operation);
                        output.Append(": ").AppendLine(generated.Error);
                    }
                }
        }
        return output.ToString().TrimEnd();
    }

    private sealed record ReportFile(int Version, int TotalInputCount,
        int SucceededCount, int FailedCount, int CanceledCount, int UnprocessedCount,
        ResultFile[] Results);

    private sealed record ResultFile(int InputIndex, bool Succeeded, string? Error,
        bool WasCanceled, int? FailedStepIndex, PdfMacroOperation? FailedOperation,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? OutputFileName,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] OutputFile[]? Outputs);

    private sealed record OutputFile(int? RecordIndex, string? OutputFileName, bool Succeeded,
        string? Error, int? FailedStepIndex, PdfMacroOperation? FailedOperation);

    private static JsonSerializerOptions ReportOptions(bool indented) => new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = indented
    };

    [JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
    [JsonSerializable(typeof(ReportFile))]
    private sealed partial class PdfMacroRunReportJsonContext : JsonSerializerContext;
}

/// <summary>The isolated result for one macro input.</summary>
public sealed record PdfMacroFileResult(int InputIndex, ReadOnlyMemory<byte>? Data,
    string? Error, bool WasCanceled)
{
    /// <summary>Gets additional exports from successful steps of this completed input.</summary>
    public IReadOnlyList<PdfMacroExport> Exports { get; init; } = [];
    /// <summary>Gets individual generated documents, including record-specific failures.</summary>
    public IReadOnlyList<PdfMacroOutput>? Outputs { get; init; }
    /// <summary>Gets the final output file name when an output operation supplied one.</summary>
    public string? OutputFileName { get; init; }
    /// <summary>Gets the zero-based step that failed, when execution reached a step.</summary>
    public int? FailedStepIndex { get; init; }
    /// <summary>Gets the operation that failed, when execution reached a step.</summary>
    public PdfMacroOperation? FailedOperation { get; init; }
    /// <summary>Gets whether content the steps removed is still in the file, because it is signed or can't be rewritten.</summary>
    public bool RemovedContentStays { get; init; }
    /// <summary>Gets the characters no font had, which pages the steps made show as question marks.</summary>
    public IReadOnlyList<Rune> MissingCharacters { get; init; } = [];
    /// <summary>Gets whether every step completed.</summary>
    public bool Succeeded => (Data.HasValue || Outputs is not null) && Error is null && !WasCanceled;
}

/// <summary>One generated PDF and its isolated values or failure.</summary>
public sealed record PdfMacroOutput(ReadOnlyMemory<byte>? Data, string? OutputFileName,
    string? Error = null, int? RecordIndex = null, IReadOnlyDictionary<string, string>? Values = null)
{
    /// <summary>Gets additional exports saved alongside this generated PDF.</summary>
    public IReadOnlyList<PdfMacroExport> Exports { get; init; } = [];
    /// <summary>Gets the zero-based macro step that failed.</summary>
    public int? FailedStepIndex { get; init; }
    /// <summary>Gets the macro operation that failed.</summary>
    public PdfMacroOperation? FailedOperation { get; init; }
    /// <summary>Gets whether content the steps removed is still in the file, because it is signed or can't be rewritten.</summary>
    public bool RemovedContentStays { get; init; }
    /// <summary>Gets the characters no font had, which pages the steps made show as question marks.</summary>
    public IReadOnlyList<Rune> MissingCharacters { get; init; } = [];
    /// <summary>Gets whether this generated document completed all remaining steps.</summary>
    public bool Succeeded => Data.HasValue && Error is null;
}

/// <summary>An additional exported file created at its macro step.</summary>
public sealed record PdfMacroExport(PdfStructuredExportFormat Format, ReadOnlyMemory<byte> Data);
