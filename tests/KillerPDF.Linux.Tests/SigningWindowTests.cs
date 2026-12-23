using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Signing;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;

namespace KillerPDF.Linux.Tests
{
    /// <summary>The signing window's kinds of signature, its lock and the words under them.</summary>
    public sealed class SigningWindowTests
    {
        [Fact]
        public void ALongerNoteMakesTheWindowTallerAndCertifyingTakesTheLockOff() => Run(() =>
        {
            var window = Open("plain", new PdfDocumentBuilder().AddBlankPage().Build());
            var kind = Named<ComboBox>(window, "Str_Sign_Kind");
            var locks = Named<CheckBox>(window, "Str_Sign_Lock");
            double before = window.Bounds.Height;
            locks.IsChecked = true;
            Assert.True(Shows(window, "Str_Sign_ClosedNote"));

            kind.SelectedIndex = 2;
            Wait(300);
            Picture(window, "certify");
            Assert.False(locks.IsChecked);
            Assert.False(locks.IsEnabled);
            Assert.True(Shows(window, "Str_Sign_NoFieldNote"));
            Assert.True(window.Bounds.Height > before, $"{before} before the note, {window.Bounds.Height} after it");
            Assert.All(window.GetVisualDescendants().OfType<ScrollViewer>().Where(s => s.GetVisualDescendants().Contains(kind)),
                scroll => Assert.True(scroll.Extent.Height <= scroll.Viewport.Height + 0.5, $"{scroll.Extent.Height} in {scroll.Viewport.Height}"));
            window.Close();
        });

        [Fact]
        public void ALockedDocumentSaysWhyAndCannotBeSigned() => Run(() =>
        {
            byte[] locked = PdfDetachedSignatureWriter.Sign(PdfDocument.Open(new PdfDocumentBuilder().AddBlankPage().Build()), _ => [0x30, 0x00],
                new PdfSignatureOptions { LockDocument = true, ReservedSignatureSize = 8 });
            var window = Open("locked", locked);
            Picture(window, "locked");
            Assert.True(Shows(window, "Str_Sign_Closed"));
            Assert.False(Named<ComboBox>(window, "Str_Sign_Kind").IsEnabled);
            Assert.False(window.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, Text("Str_Sign_Sign"))).IsEnabled);
            window.Close();
        });

        private static SignDocumentDialog Open(string name, byte[] file)
        {
            string path = Path.Combine(Folder, name + ".pdf");
            File.WriteAllBytes(path, file);
            var window = new SignDocumentDialog(null, path);
            window.Show();
            Wait(500);
            return window;
        }

        private static string Text(string key) => (string)Application.Current!.FindResource(key)!;

        private static T Named<T>(Window window, string key) where T : Control =>
            window.GetVisualDescendants().OfType<T>().Single(c => AutomationProperties.GetName(c) == Text(key));

        private static bool Shows(Window window, string key) =>
            window.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == Text(key));

        // A picture of the window, when KP_LINUX_PNG_DIR says where to.
        private static void Picture(Window window, string name)
        {
            using var frame = window.CaptureRenderedFrame();
            if (Environment.GetEnvironmentVariable("KP_LINUX_PNG_DIR") is { Length: > 0 } folder)
                frame?.Save(Path.Combine(folder, name + ".png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
    }
}
