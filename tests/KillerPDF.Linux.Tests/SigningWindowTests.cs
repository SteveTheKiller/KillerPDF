using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Signing;
using KillerPDF.Controls;
using KillerPDF.Services.Signing;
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

            // Nobody chose that height, so it isn't kept, and a note that goes takes it back.
            var next = Open("plain", new PdfDocumentBuilder().AddBlankPage().Build());
            Assert.Equal(before, next.Bounds.Height, 0);
            Named<CheckBox>(next, "Str_Sign_Lock").IsChecked = true;
            Named<ComboBox>(next, "Str_Sign_Kind").SelectedIndex = 2;
            Wait(300);
            Assert.True(next.Bounds.Height > before);
            Named<ComboBox>(next, "Str_Sign_Kind").SelectedIndex = 0;
            Wait(300);
            Assert.Equal(before, next.Bounds.Height, 0);
            next.Close();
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

        [Fact]
        public void TheVisibleSignatureIsDraggedAndSizedOnThePage() => Run(() =>
        {
            var window = Open("place", new PdfDocumentBuilder().AddBlankPage(612, 792).AddBlankPage(792, 612).Build());
            var placer = window.GetVisualDescendants().OfType<SignaturePlacer>().Single();
            var width = Named<TextBox>(window, "Str_Sign_Width");
            var position = Named<ComboBox>(window, "Str_Sign_Position");
            Assert.Equal(new SignaturePart(36, 672, 240, 84), placer.Part);
            double factor = placer.Box.Bounds.Width / 240;
            void Drag(Point from, double x, double y)
            {
                window.MouseDown(from, Avalonia.Input.MouseButton.Left);
                window.MouseMove(from + new Point(x / 2, y / 2) * factor);
                window.MouseMove(from + new Point(x, y) * factor);
                window.MouseUp(from + new Point(x, y) * factor, Avalonia.Input.MouseButton.Left);
                Wait(50);
            }
            Point At(double x, double y) => placer.Box.TranslatePoint(new Point(placer.Box.Bounds.Width * x, placer.Box.Bounds.Height * y), window)!.Value;
            void IsAt(double x, double y, double w, double h) => Assert.True(Math.Abs(placer.Part.X - x) < 2 && Math.Abs(placer.Part.Y - y) < 2
                && Math.Abs(placer.Part.Width - w) < 2 && Math.Abs(placer.Part.Height - h) < 2, $"{placer.Part}, not {x} {y} {w} {h}");

            Drag(At(0.5, 0.5), 200, -300);
            Picture(window, "placed");
            IsAt(236, 372, 240, 84);
            Assert.Equal(4, position.SelectedIndex);
            // The lower right corner, and then the upper left one far past the smallest size.
            Drag(At(1, 1), 60, 30);
            IsAt(236, 372, 300, 114);
            Assert.Equal(Math.Round(placer.Part.Width).ToString(), width.Text);
            Drag(At(0, 0), 290, 20);
            IsAt(464, 392, 72, 94);
            // It can't leave the page.
            Drag(At(0.5, 0.5), 500, 500);
            IsAt(540, 698, 72, 94);

            // The settings beside the page move it too, and it keeps its corner at any size and on any page.
            position.SelectedIndex = 3;
            width.Text = "200";
            Wait(50);
            IsAt(612 - 36 - 200, 36, 200, 94);
            Named<TextBox>(window, "Str_Sign_Page").Text = "2";
            Wait(50);
            Assert.Equal(1, placer.PageIndex);
            IsAt(792 - 36 - 200, 36, 200, 94);

            placer.Box.Focus();
            window.KeyPressQwerty(Avalonia.Input.PhysicalKey.ArrowLeft, Avalonia.Input.RawInputModifiers.None);
            window.KeyPressQwerty(Avalonia.Input.PhysicalKey.ArrowDown, Avalonia.Input.RawInputModifiers.Control);
            window.KeyPressQwerty(Avalonia.Input.PhysicalKey.ArrowRight, Avalonia.Input.RawInputModifiers.Shift | Avalonia.Input.RawInputModifiers.Control);
            Wait(50);
            IsAt(555, 46, 210, 94);
            window.Close();
        });

        // What is signed is what the page showed, at its place, with the handwritten signature and the look kept for next time.
        [Fact]
        public void ASavedLookWithAHandwrittenSignatureIsSignedAsItIsShown() => Run(() =>
        {
            var store = new Services.SignatureStore();
            store.Load();
            var pen = new SavedSignature { Name = "Hand", StrokeWidth = 8, Strokes = [[.. Enumerable.Range(0, 20).Select(i => new SerializablePoint { X = 20 + i * 18, Y = 20 + i * 5 })]] };
            store.Add(pen);
            Assert.True(store.Persist());
            byte[] page = new PdfDocumentBuilder().AddBlankPage(612, 792).Build();
            var first = Open("look", page);
            Named<ComboBox>(first, "Str_Sign_Hand").SelectedIndex = Named<ComboBox>(first, "Str_Sign_Hand").Items.IndexOf("Hand");
            var words = first.GetVisualDescendants().OfType<TextBox>().Single(b => b.AcceptsReturn);
            words.Text = "Signed: {name}";
            Named<TextBox>(first, "Str_Sign_Height").Text = "60";
            first.SaveLook("Mine");
            first.Close();

            var second = Open("look", page);
            Assert.NotEqual("Signed: {name}", second.GetVisualDescendants().OfType<TextBox>().Single(b => b.AcceptsReturn).Text);
            var looks = Named<ComboBox>(second, "Str_Sign_Look");
            looks.SelectedIndex = looks.Items.IndexOf("Mine");
            Wait(200);
            Picture(second, "look");
            Assert.Equal("Signed: {name}", second.GetVisualDescendants().OfType<TextBox>().Single(b => b.AcceptsReturn).Text);
            Assert.Equal("Hand", Named<ComboBox>(second, "Str_Sign_Hand").SelectedItem);
            var placer = second.GetVisualDescendants().OfType<SignaturePlacer>().Single();
            Assert.Equal(new SignaturePart(36, 696, 240, 60), placer.Part);
            using var key = System.Security.Cryptography.RSA.Create(2048);
            using var certificate = new System.Security.Cryptography.X509Certificates.CertificateRequest("CN=Look Signer", key,
                System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.RSASignaturePadding.Pkcs1)
                .CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
            // Without a reason and a place, only their lines are left out.
            var text = second.GetVisualDescendants().OfType<TextBox>().Single(b => b.AcceptsReturn);
            text.Text = "By {name}\nReason: {reason}\nLocation: {location}\nSigned in {location}";
            Assert.True(second.TryBuildVisibleAppearance(certificate, out var bare));
            Assert.Equal("By Look Signer\nSigned in", bare!.Text);
            text.Text = "Signed: {name}";
            Assert.True(second.TryBuildVisibleAppearance(certificate, out var visible));
            Assert.Equal((0, 36d, 36d, 240d, 60d), (visible!.PageIndex, Math.Round(visible.Left, 3), Math.Round(visible.Bottom, 3), Math.Round(visible.Width, 3), Math.Round(visible.Height, 3)));
            string source = Path.Combine(Folder, "look.pdf"), signed = Path.Combine(Folder, "look-signed.pdf");
            new PdfSigner().Sign(source, signed, certificate, new PdfSigner.SignInfo("", "", "", visible));
            var result = PdfDocument.Open(File.ReadAllBytes(signed));
            Assert.Contains("Look Signer", PdfStructuredExport.ToPlainText(result) + PdfSignatureReader.Read(result)[0].SignerName);
            var shown = new KillerPdf.Engine.Rendering.PdfPageRenderer(result).Render(0, new KillerPdf.Engine.Rendering.PdfRenderOptions(612, 792));
            int ink = 0;
            for (int y = 700; y < 752; y++) for (int x = 40; x < 136; x++) if (shown.Pixels.Span[(y * 612 + x) * 4] < 128) ink++;
            Assert.True(ink > 60, $"{ink} dark pixels of handwriting");
            second.Close();

            // Without the handwritten signature the look still works.
            store.Remove(pen);
            store.Persist();
            var third = Open("look", page);
            third.ChooseLook("Mine");
            Assert.Equal(0, Named<ComboBox>(third, "Str_Sign_Hand").SelectedIndex);
            Assert.True(third.TryBuildVisibleAppearance(certificate, out _));
            third.Close();
        });

        [Fact]
        public void ACertifiedDocumentKeepsTheSignatureInItsField() => Run(() =>
        {
            var source = PdfDocument.Open(new PdfDocumentBuilder().AddBlankPage(300, 400).AddBlankPage(300, 400).AddSignatureField(1, "approval", 20, 30, 120, 40).Build());
            var window = Open("infield", PdfDetachedSignatureWriter.Sign(source, _ => [0x30, 0x00], new PdfSignatureOptions
            {
                FieldName = "Signature1", ReservedSignatureSize = 8, CertificationPermission = PdfSignatureCertificationPermission.FormFillingAndSignatures
            }));
            var placer = window.GetVisualDescendants().OfType<SignaturePlacer>().Single();
            Picture(window, "infield");
            Assert.Equal(1, placer.PageIndex);
            var part = placer.Part;
            Assert.Equal((20, 330, 120, 40), (Math.Round(part.X), Math.Round(part.Y), Math.Round(part.Width), Math.Round(part.Height)));
            var middle = placer.Box.TranslatePoint(new Point(20, 10), window)!.Value;
            window.MouseDown(middle, Avalonia.Input.MouseButton.Left);
            window.MouseMove(middle + new Point(50, -50));
            window.MouseUp(middle + new Point(50, -50), Avalonia.Input.MouseButton.Left);
            Assert.Equal(part, placer.Part);
            Assert.False(Named<ComboBox>(window, "Str_Sign_Position").IsEnabled);
            window.Close();
        });

        // The system writes Arabic, and its letters are as smooth as any other: many of their pixels are neither ink nor paper.
        [Fact]
        public void ArabicWordsAreSmooth() => Run(() =>
        {
            var picture = SignatureFace.Picture(240, 84, new VisibleLook("موقّع رقميًا بواسطة", 14, _ => null, null, SignatureText.Shape), 960);
            int ink = 0, edge = 0;
            for (int y = 16; y < picture.Height - 16; y++) for (int x = 16; x < picture.Width - 16; x++)
            {
                int gray = picture.Pixels.Span[(y * picture.Width + x) * 4];
                if (gray < 60) ink++; else if (gray < 220) edge++;
            }
            Assert.True(ink > 300 && edge > ink / 5, $"{ink} pixels of ink, {edge} at its edges");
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
