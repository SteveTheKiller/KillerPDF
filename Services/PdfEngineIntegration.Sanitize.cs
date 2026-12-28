using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;
using KillerPdf.Engine.Writing;

namespace KillerPDF.Services;

// The phone app compiles this file too, so it uses nothing but the engine.
internal static partial class PdfEngineIntegration
{
    /// <summary>The program that wrote the file, which is KillerPDF once it saves new properties.</summary>
    internal const string ProducerName = "KillerPDF";

    /// <summary>The kinds of hidden information removed after a redaction.</summary>
    internal sealed record SanitizeChoices(bool Comments, bool Attachments, bool FormFields,
        bool HiddenLayers, bool Scripts, bool Links, bool Bookmarks);

    internal static PdfOptimizationResult Sanitize(byte[] original, SanitizeChoices choices)
    {
        PdfDocument document = PdfDocument.Open(original);
        if (choices.Links)
        {
            var reader = new PdfLinkReader(document);
            var editor = new PdfIncrementalAnnotationEditor(document);
            bool removed = false;
            int pageCount = PdfPageInformation.Read(document).Count;
            // Every link goes, so the list checks only the subtype and a link the reader cannot read is removed too.
            for (int pageIndex = 0; pageIndex < pageCount; pageIndex++)
                foreach (int annotationIndex in reader.ReadLinkAnnotationIndexes(pageIndex).OrderByDescending(index => index))
                {
                    editor.RemoveAnnotationAt(pageIndex, annotationIndex);
                    removed = true;
                }
            if (removed) document = PdfDocument.Open(editor.Build());
        }
        // Destination names are written by authors and often repeat headings, so they are renamed
        // to plain numbers and every link to them follows.
        document = PdfNamedDestinationAnonymizer.Apply(document);
        PdfOptimizationOptions settings = PdfOptimizationOptions.ForDocument(document) with
        {
            RepairHarmlessArtifacts = true,
            ReplaceDanglingReferences = true,
            RemoveMetadata = true,
            RemovePageThumbnails = true,
            RemoveComments = choices.Comments,
            RemoveAttachments = choices.Attachments,
            RemoveFormFields = choices.FormFields,
            RemoveXfaData = choices.FormFields,
            FlattenOptionalContent = choices.HiddenLayers,
            RemoveDocumentJavaScript = choices.Scripts,
            RemoveOpenAction = choices.Scripts,
            RemoveBookmarks = choices.Bookmarks,
            PruneUnusedPageResources = true,
            PruneUnreachableObjects = true,
            AllowSignatureInvalidation = true
        };
        return PdfOptimizer.CreatePlan(document, settings).Apply() with { OriginalSize = original.Length };
    }

    /// <summary>The redacted words still found anywhere in a finished file, as a warning names them, or an empty
    /// string when none is left. A check that could not run proves nothing, so it names every word.</summary>
    internal static string SurvivingWords(ReadOnlyMemory<byte> finished, IReadOnlyCollection<string> terms)
    {
        if (terms.Count == 0) return "";
        string[] left = [];
        try
        {
            PdfRedactionVerificationReport report = PdfContentRedaction.FindSurvivingText(finished, terms);
            if (report.Succeeded) return "";
            left = [.. terms.Where(term => report.Findings.Any(finding =>
                finding.Message.Contains("'" + term + "'", StringComparison.OrdinalIgnoreCase)))];
        }
        // Any failure, such as InvalidDataException from a damaged file, means the check did not run.
        catch (Exception error) when (error is not OutOfMemoryException) { }
        return string.Join(", ", (left.Length > 0 ? left : terms).Select(term => "\u201c" + term + "\u201d"));
    }
}
