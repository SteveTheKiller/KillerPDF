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
        // An intact signature made with one's own certificate was called "Invalid".
        [Theory]
        [InlineData("EnUS")]
        [InlineData("De")]
        public void TheSidePanelSaysWhatIsWrongWithAnIntactSignature(string language) => Run(() =>
        {
            Services.LocaleManager.Apply(Enum.Parse<Services.Locale>(language));
            using var key = System.Security.Cryptography.RSA.Create(2048);
            using var certificate = new System.Security.Cryptography.X509Certificates.CertificateRequest("CN=Panel Test", key,
                System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.RSASignaturePadding.Pkcs1)
                .CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
            string plain = Path.Combine(Folder, "plain.pdf"), path = Path.Combine(Folder, "signed.pdf");
            File.WriteAllBytes(plain, new KillerPdf.Engine.Authoring.PdfDocumentBuilder().AddBlankPage(612, 792).Build());
            new Services.Signing.PdfSigner().Sign(plain, path, certificate, new Services.Signing.PdfSigner.SignInfo("", "", ""));
            var update = new KillerPdf.Engine.Writing.PdfIncrementalUpdateBuilder(PdfDocument.Open(File.ReadAllBytes(path)));
            update.AddObject(new KillerPdf.Engine.Objects.PdfInteger(1));
            File.WriteAllBytes(path, update.Build());
            // Closing with a tab open would ask about it, and nobody is here to answer.
            App.SetSetting("RememberChoiceLocked", "1");
            var window = new Shell.MainWindow([path]);
            window.Show();
            Wait(3000);
            var tab = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "SidebarSignaturesTab");
            tab.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Wait(1500);
            using (var frame = window.CaptureRenderedFrame())
                if (Environment.GetEnvironmentVariable("KP_LINUX_PNG_DIR") is { Length: > 0 } folder)
                    frame?.Save(Path.Combine(folder, $"signatures-panel-{language}.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            string?[] texts = [.. window.GetVisualDescendants().OfType<TreeViewItem>().Where(row => row.IsEffectivelyVisible)
                .SelectMany(row => row.GetVisualDescendants().OfType<TextBlock>()).Select(t => t.Text)];
            string words = Application.Current!.FindResource("Str_Panel_SigCertNotTrusted") + ", " + Application.Current!.FindResource("Str_Panel_SigChanged");
            Services.LocaleManager.Apply(Services.Locale.EnUS);
            Assert.Contains(words, texts);
            var status = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == words);
            var panel = window.GetVisualDescendants().OfType<DockPanel>().Single(d => d.Name == "SidebarListPanel");
            Assert.True(status.TranslatePoint(new Point(status.Bounds.Width, 0), panel)!.Value.X <= panel.Bounds.Width);
            window.Close();
        });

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

        // The boxes left 14 of their 24 for a line of text that needs more, so g and p lost their tails.
        [Fact]
        public void TheSmallBoxesShowWholeLetters() => Run(() =>
        {
            byte[] page = new PdfDocumentBuilder().AddBlankPage().Build();
            var sign = Open("letters", page);
            Picture(sign, "letters");
            AssertWholeLetters(sign);
            Assert.Equal(4, sign.GetVisualDescendants().OfType<TextBox>().Single(b => b.AcceptsReturn).Text!.Split('\n').Length);
            sign.Close();

            var print = new PrintPreviewWindow(null, 1, [816], [1056], 0, Path.Combine(Folder, "letters.pdf"), null);
            print.Show();
            Wait(1000);
            Picture(print, "print");
            AssertWholeLetters(print);
            print.Close();
        });

        private static void AssertWholeLetters(Window window)
        {
            var boxes = window.GetVisualDescendants().OfType<TextBox>().Where(b => b.IsEffectivelyVisible && !b.AcceptsReturn).ToArray();
            Assert.NotEmpty(boxes);
            Assert.All(boxes, box =>
            {
                double room = box.Bounds.Height - box.Padding.Top - box.Padding.Bottom - box.BorderThickness.Top - box.BorderThickness.Bottom;
                double line = new Avalonia.Media.TextFormatting.TextLayout("gp", new Avalonia.Media.Typeface(box.FontFamily), box.FontSize, null).Height;
                Assert.True(room >= line - 0.5, $"{AutomationProperties.GetName(box) ?? box.Text}: {room} for a line of {line}");
            });
        }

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
