using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;
using KillerPDF.Services;
using KillerPDF.Tests;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;
using static KillerPDF.Linux.Tests.SaveGuardTests;

namespace KillerPDF.Linux.Tests
{
    /// <summary>What was replaced or deleted in the window is gone from the file its Save writes.</summary>
    public sealed class RemovedContentTests
    {
        private const string Old = "GONEMARKER";

        [Fact]
        public void AReplacedAnswerIsNotInTheSavedForm() => With("answer", 612, (window, viewer, path) =>
        {
            Assert.True(FileContent.Holds(File.ReadAllBytes(path), Old));
            viewer.FormTextValuesRef["f"] = "new";
            viewer.IsDirtyRef = true;

            Assert.Empty(Answering(window, () => window.Drive("save", ""), _ => null));

            byte[] saved = File.ReadAllBytes(path);
            Assert.Equal("new", PdfFormCalculation.ReadValues(PdfDocument.Open(saved))["f"]);
            Assert.False(FileContent.Holds(saved, Old));
        }, source: new PdfIncrementalPageEditor(PdfDocument.Open(Pdf(2, 612))).AddTextField(0, "f", 72, 600, 200, 20, Old, defaultValue: "").Build());

        [Fact]
        public void ADeletedMeasurementIsNotInTheSavedFile() => With("measurement", 612, (window, viewer, path) =>
        {
            Assert.True(FileContent.Holds(File.ReadAllBytes(path), Old));
            Assert.Single(viewer.AnnotationsRef[0]);
            viewer.AnnotationsRef[0].Clear();
            viewer.IsDirtyRef = true;

            Assert.Empty(Answering(window, () => window.Drive("save", ""), _ => null));

            byte[] saved = File.ReadAllBytes(path);
            Assert.Empty(PdfEngineIntegration.ReadMeasurements(PdfDocument.Open(saved)));
            Assert.False(FileContent.Holds(saved, Old));
        }, source: Measured());

        private static byte[] Measured()
        {
            string path = Path.Combine(Folder, "measured-source.pdf");
            File.WriteAllBytes(path, Pdf(2, 612));
            PdfEngineIntegration.WriteMeasurements(path, [new PdfEngineIntegration.MeasurementData(0, PdfMeasurementKind.Distance,
                [new PdfPoint(72, 72), new PdfPoint(144, 72)], false, new PdfMeasurementProfile("1 in = 10 ft", 10.0 / 72, "ft", 2), Old,
                new PdfRgbColor(1, 0, 0), 2, 1, new PdfPoint(108, 84), 10)]);
            return File.ReadAllBytes(path);
        }
    }
}
