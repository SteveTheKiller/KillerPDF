using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Security;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>Document Info, Protect Document, Remove Password, Reduce File Size and Save Flattened PDF:
    /// each drawn for a look, and what each writes.</summary>
    public sealed class DocumentPageTests
    {
        private static TextBox Box(Phone phone, string name) =>
            phone.App.GetVisualDescendants().OfType<TextBox>().First(b => AutomationProperties.GetName(b) == name);

        private static async Task Open(Phone phone, string name, byte[] bytes)
        {
            await phone.Open(new Disk(name, bytes, "key-" + name).Picked);
            phone.Settle();
        }

        private static void FromTools(Phone phone, string row)
        {
            phone.App.Viewer!.ShowPanel(true);
            phone.Settle();
            phone.Tap(phone.App.Kit.W["Rail_DocumentTools"]);
            phone.Tap(row);
            phone.Settle();
        }

        [Theory]
        [InlineData("Dark", null)]
        [InlineData("98SE", null)]
        [InlineData("Dark", "HeIL")]
        public Task DocumentInfoIsWrittenIntoTheFile(string theme, string? language) => Phone.Run(async phone =>
        {
            Settings.Set("Theme", theme);
            phone.App.Restyle();
            var builder = new PdfDocumentBuilder();
            builder.AddPage(612, 792, new PdfContentStreamBuilder());
            builder.SetMetadata(new PdfDocumentMetadata { Title = "Old title", Author = "Someone", Producer = "Test maker" });
            await Open(phone, "Info.pdf", builder.Build());
            var w = phone.App.Kit.W;
            FromTools(phone, w["DocInfo_Suffix"]);
            var info = Assert.IsType<InfoPage>(phone.App.Front);
            Assert.Equal("Old title", Box(phone, w["DocInfo_Title"]).Text);
            Box(phone, w["DocInfo_Title"]).Text = "New title";
            Box(phone, w["DocInfo_Subject"]).Text = "What it is about";
            phone.Settle();
            phone.Picture($"info-{theme}-{language ?? "en"}");
            phone.Tap(w["DocInfo_Save"]);
            await info.Saving;
            await phone.Done();
            var read = PdfDocumentInformation.Read(phone.App.Reading!.File.Document);
            Assert.Equal("New title", read.Title);
            Assert.Equal("Someone", read.Author);
            Assert.Equal("What it is about", read.Subject);
            Assert.Equal("KillerPDF", read.Producer);
            Assert.True(phone.App.Reading.Changed);
        }, language: language);

        // The old details must not stay readable in an earlier revision of the file. Only a signed file keeps
        // them, because writing it again would break the signature, and then the phone says so.
        [Theory]
        [InlineData("plain")]
        [InlineData("locked")]
        [InlineData("signed")]
        public Task OldDetailsLeaveTheFileUnlessItIsSigned(string kind) => Phone.Run(async phone =>
        {
            byte[] bytes = new PdfDocumentBuilder().AddBlankPage()
                .SetMetadata(new PdfDocumentMetadata { Title = "GONEMARKER", Producer = "Test maker" }).Build();
            if (kind == "locked")
                bytes = KillerPdf.Engine.Writing.PdfDocumentEncryptionWriter.EncryptWithPasswords(KillerPdf.Engine.Documents.PdfDocument.Open(bytes),
                    new PdfPasswordEncryptionOptions { UserPassword = "hunter2", OwnerPassword = "hunter2" });
            if (kind == "signed")
                bytes = KillerPdf.Engine.Signing.PdfDetachedSignatureWriter.Sign(KillerPdf.Engine.Documents.PdfDocument.Open(bytes),
                    _ => [0x30, 0x00], new KillerPdf.Engine.Signing.PdfSignatureOptions { ReservedSignatureSize = 16 });
            var disk = new Disk("Info.pdf", bytes, "key-info");
            if (kind == "locked")
            {
                phone.Host.Next = disk.Picked;
                phone.Settle();
                phone.Tap(phone.App.Kit.W.Name("TT_Open"));
                for (int i = 0; i < 200 && phone.Named("Password") is not TextBox; i++) { await Task.Delay(25); phone.Settle(); }
                ((TextBox)phone.Named("Password")!).Text = "hunter2";
                phone.Tap(phone.App.Kit.W["Btn_Open"]);
                await phone.Done();
            }
            else await phone.Open(disk.Picked);
            phone.Settle();
            var w = phone.App.Kit.W;
            FromTools(phone, w["DocInfo_Suffix"]);
            var info = Assert.IsType<InfoPage>(phone.App.Front);
            Box(phone, w["DocInfo_Title"]).Text = "New title";
            phone.Settle();
            phone.Tap(w["DocInfo_Save"]);
            await info.Saving;
            await phone.Done();
            phone.Settle();
            var file = phone.App.Reading!.File;
            Assert.Equal("New title", PdfDocumentInformation.Read(file.Document).Title);
            Assert.Equal(kind == "locked", file.Document.IsEncrypted);
            // One revision ends once. The words of a locked file can't be searched, its revisions can be counted.
            string text = System.Text.Encoding.Latin1.GetString(file.Bytes);
            Assert.Equal(kind == "signed", text.Split("%%EOF").Length > 2);
            Assert.Equal(kind == "signed", text.Contains("GONEMARKER"));
            Assert.Equal(kind == "signed", phone.Shows(w["DocInfo_OldStay"]));
        });

        [Fact]
        public Task ProtectWritesACopyThatNeedsThePassword() => Phone.Run(async phone =>
        {
            await Open(phone, "Plain.pdf", Fixtures.ThreePages());
            var w = phone.App.Kit.W;
            var target = new Disk("Plain-protected.pdf", [], "key-protected");
            phone.Host.SaveTo = target;
            FromTools(phone, w.Short("Menu_ProtectDocument"));
            var protect = Assert.IsType<ProtectPage>(phone.App.Front);
            Box(phone, w["Protect_Password"]).Text = "hunter2";
            Box(phone, w["Protect_Confirm"]).Text = "hunter3";
            phone.Tap(w["Protect_Protect"]);
            await protect.Writing;
            phone.Settle();
            phone.Picture("protect-mismatch");
            Assert.Equal(0, target.Writes);
            Box(phone, w["Protect_Confirm"]).Text = "hunter2";
            phone.Tap(w["Protect_Protect"]);
            await protect.Writing;
            Assert.Equal("Plain-protected.pdf", phone.Host.Suggested);
            Assert.Equal(1, target.Writes);
            Assert.Throws<PasswordNeeded>(() => PdfFile.Open(target.Bytes, "x"));
            var opened = PdfFile.Open(target.Bytes, "x", "hunter2");
            Assert.Equal(3, opened.Pages.Count);
            Assert.False(phone.App.Reading!.File.Document.IsEncrypted);
            Assert.False(phone.App.Reading.Changed);
        });

        [Fact]
        public Task RemovePasswordAsksForTheOwnersOnALimitedFile() => Phone.Run(async phone =>
        {
            var limited = new PdfPasswordEncryptionOptions { UserPassword = "hunter2", OwnerPassword = "owner-hunter2", AllowContentCopying = false };
            var disk = new Disk("Locked.pdf", Fixtures.ThreePages(password: limited), "key-locked");
            phone.Host.Next = disk.Picked;
            phone.Settle();
            phone.Tap(phone.App.Kit.W.Name("TT_Open"));
            for (int i = 0; i < 200 && phone.Named("Password") is not TextBox; i++) { await Task.Delay(25); phone.Settle(); }
            ((TextBox)phone.Named("Password")!).Text = "hunter2";
            phone.Tap(phone.App.Kit.W["Btn_Open"]);
            await phone.Done();
            FromTools(phone, phone.App.Kit.W["Menu_RemovePassword"]);
            for (int i = 0; i < 200 && phone.Named("Password") is not TextBox; i++) { await Task.Delay(25); phone.Settle(); }
            phone.Picture("unprotect-owner");
            ((TextBox)phone.Named("Password")!).Text = "owner-hunter2";
            phone.Tap(phone.App.Kit.W["Btn_Open"]);
            for (int i = 0; i < 200 && disk.Writes == 0; i++) { await Task.Delay(25); phone.Settle(); }
            Assert.Equal(1, disk.Writes);
            Assert.False(PdfFile.Open(disk.Bytes, "x").Document.IsEncrypted);
            Assert.False(phone.App.Reading!.Changed);
            phone.App.Reading.Undo();
            Assert.True(phone.App.Reading.File.Document.IsEncrypted);
        });

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public Task ReduceWritesASmallerCopyThatKeepsItsPassword(bool locked) => Phone.Run(async phone =>
        {
            var builder = new PdfDocumentBuilder();
            builder.AddPage(612, 792, new PdfContentStreamBuilder().DrawImage(Photo(1600, 1600), 72, 300, 144, 144));
            if (locked) builder.SetPasswordEncryption(Fixtures.Locked);
            byte[] original = builder.Build();
            if (locked)
            {
                var disk = new Disk("Photo.pdf", original, "key-photo");
                phone.Host.Next = disk.Picked;
                phone.Settle();
                phone.Tap(phone.App.Kit.W.Name("TT_Open"));
                for (int i = 0; i < 200 && phone.Named("Password") is not TextBox; i++) { await Task.Delay(25); phone.Settle(); }
                ((TextBox)phone.Named("Password")!).Text = "hunter2";
                phone.Tap(phone.App.Kit.W["Btn_Open"]);
                await phone.Done();
            }
            else await Open(phone, "Photo.pdf", original);
            var target = new Disk("Photo-reduced.pdf", [], "key-reduced");
            phone.Host.SaveTo = target;
            FromTools(phone, phone.App.Kit.W.Short("Menu_ReduceSize"));
            var reduce = Assert.IsType<ReducePage>(phone.App.Front);
            if (!locked) phone.Picture("reduce");
            phone.Tap(phone.App.Kit.W["Reduce_Title"]);
            await reduce.Writing;
            Assert.Equal("Photo-reduced.pdf", phone.Host.Suggested);
            Assert.Equal(1, target.Writes);
            Assert.True(target.Bytes.Length < original.Length / 4, $"{target.Bytes.Length} of {original.Length}");
            if (locked) Assert.Throws<PasswordNeeded>(() => PdfFile.Open(target.Bytes, "x"));
            var smaller = PdfFile.Open(target.Bytes, "x", locked ? "hunter2" : null);
            var page = smaller.Render(0, 612, default);
            // The photo is still there, in its colors: the middle of it is mostly red.
            int at = ((int)(page.Height * (1 - 372 / 792.0)) * page.Width + 144) * 4;
            Assert.True(page.Pixels[at + 2] > 150 && page.Pixels[at + 1] < 120, $"{page.Pixels[at + 2]},{page.Pixels[at + 1]}");
        });

        [Theory]
        [InlineData("Dark", null)]
        [InlineData("Dark", "HeIL")]
        public Task FlattenWritesPicturesAtThePageSizes(string theme, string? language) => Phone.Run(async phone =>
        {
            Settings.Set("Theme", theme);
            phone.App.Restyle();
            await Open(phone, "Three.pdf", Fixtures.ThreePages());
            var target = new Disk("Three-flattened.pdf", [], "key-flat");
            phone.Host.SaveTo = target;
            var w = phone.App.Kit.W;
            FromTools(phone, w["Dlg_SaveFlattened"]);
            var flatten = Assert.IsType<FlattenPage>(phone.App.Front);
            phone.Choose(w.Short("Tf_ColorMode"), w["Tf_Grayscale"]);
            phone.Settle();
            phone.Picture($"flatten-{theme}-{language ?? "en"}");
            phone.Tap(phone.App.GetVisualDescendants().OfType<Button>().Last(b => AutomationProperties.GetName(b) == w["Dlg_SaveFlattened"]));
            await flatten.Writing;
            Assert.Equal(1, target.Writes);
            var flat = PdfFile.Open(target.Bytes, "x");
            Assert.Equal(3, flat.Pages.Count);
            Assert.Equal(phone.App.Reading!.File.Pages, flat.Pages);
            var page = flat.Render(0, 612, default);
            int at = ((int)(page.Height * (1 - 660 / 792.0)) * page.Width + 170) * 4;
            // The red square came through gray.
            Assert.InRange(Math.Abs(page.Pixels[at + 2] - page.Pixels[at]), 0, 8);
        }, language: language);

        [Fact]
        public Task JpegMadeHereDecodesToWhatWentIn() => Phone.Run(phone =>
        {
            foreach (int components in new[] { 1, 3 })
            {
                const int width = 37, height = 21;
                var samples = new byte[width * height * components];
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                        for (int c = 0; c < components; c++)
                            samples[(y * width + x) * components + c] = (byte)(c == 0 ? x * 6 : c == 1 ? y * 10 : 128);
                byte[] jpeg = Jpeg.Encode(samples, width, height, components, 90);
                var decoded = Assert.IsType<Picture>(phone.Host.Decode(jpeg));
                Assert.Equal(width, decoded.Width);
                Assert.Equal(height, decoded.Height);
                var bgra = decoded.Pixels;
                foreach (var (x, y) in new[] { (3, 3), (30, 5), (18, 17) })
                {
                    int at = (y * width + x) * 4;
                    Assert.InRange(bgra[at + 2], x * 6 - 12, x * 6 + 12);
                    if (components == 3) Assert.InRange(bgra[at + 1], y * 10 - 12, y * 10 + 12);
                }
            }
            return Task.CompletedTask;
        });

        // A large photo that is mostly red, with noise so it does not shrink to nothing.
        private static PdfImage Photo(int width, int height)
        {
            var rgb = new byte[width * height * 3];
            var random = new Random(7);
            for (int i = 0; i < rgb.Length; i += 3)
                (rgb[i], rgb[i + 1], rgb[i + 2]) = ((byte)random.Next(200, 256), (byte)random.Next(0, 60), (byte)random.Next(0, 60));
            return PdfImage.FromRgb(width, height, rgb);
        }
    }
}
