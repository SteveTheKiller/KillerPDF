using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Signing;
using KillerPDF.Services.Signing;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>Signing with a certificate file or one the phone keeps, and the signatures a file has.</summary>
    public sealed class SignTests
    {
        private static async Task<Disk> Open(Phone phone)
        {
            var disk = new Disk("Contract.pdf", Fixtures.Blank(), "key-contract");
            await phone.Open(disk.Picked);
            return disk;
        }

        private static SignPage Signer(Phone phone)
        {
            phone.App.Viewer!.ShowPanel(true);
            phone.Settle();
            phone.Tap(phone.App.Kit.W["Rail_DocumentTools"]);
            phone.Tap(phone.App.Kit.W["Sign_Name"]);
            return Assert.IsType<SignPage>(phone.App.Front);
        }

        // Waits for the password card, answers it, and waits for what it was for.
        private static async Task Answer(Phone phone, string password, Func<Task> waiting)
        {
            for (int i = 0; i < 200 && phone.Named("Password") is not TextBox; i++) { await Task.Delay(25); phone.Settle(); }
            ((TextBox)phone.Named("Password")!).Text = password;
            phone.Tap(phone.App.Kit.W["Btn_Open"]);
            await waiting();
            phone.Settle();
        }

        private static async Task FromFile(Phone phone, SignPage page, string password = "hunter2")
        {
            phone.Host.NextCertificate = Fixtures.Hand("Me.pfx", Fixtures.CertificateFile("hunter2"));
            phone.Tap(phone.App.Kit.W.Name("Sign_FromFile"));
            await Answer(phone, password, () => password == "hunter2" ? page.Choosing : Task.CompletedTask);
        }

        private static async Task Sign(Phone phone, SignPage page)
        {
            phone.Tap(phone.App.Kit.W["Sign_Sign"]);
            await page.Signing;
            await phone.Done();
        }

        private static IReadOnlyList<PdfSignatureInfo> SignaturesIn(byte[] bytes) => PdfSignatureReader.Read(PdfDocument.Open(bytes));

        private static bool Holds(byte[] bytes, PdfSignatureInfo signature) =>
            PdfSignatureVerifier.VerifyIntegrity(PdfDocument.Open(bytes), signature).IsCryptographicallyValid;

        [Fact]
        public Task ACertificateFileSignsAndTheFileIsSaved() => Phone.Run(async phone =>
        {
            var disk = await Open(phone);
            var page = Signer(phone);
            await FromFile(phone, page);
            phone.Picture("sign-chosen");
            ((TextBox)phone.Find(phone.App.Kit.W["Sign_Reason"])).Text = "Approved";
            await Sign(phone, page);
            var signature = Assert.Single(SignaturesIn(disk.Bytes));
            Assert.True(signature.IsSigned);
            Assert.Equal("Test Signer", signature.SignerName);
            Assert.Equal("Approved", signature.Reason);
            Assert.True(Holds(disk.Bytes, signature));
            Assert.False(phone.App.Reading!.Changed);
            Assert.Null(phone.App.Front);
        });

        [Fact]
        public Task ClearAllDataTakesTheKeptCertificateToo() => Phone.Run(async phone =>
        {
            await Open(phone);
            await FromFile(phone, Signer(phone));
            string kept = Path.Combine(phone.Host.DataFolder, "signing.pfx");
            Assert.True(File.Exists(kept));
            var settings = new SettingsPage(phone.App);
            phone.App.Show(settings);
            phone.Settle();
            phone.Tap(phone.App.Kit.W["ClearAllData"]);
            phone.Settle();
            phone.Tap(phone.App.Kit.W["ClearAllData"]);   // the question's own button, over the page's
            await settings.Clearing;
            Assert.False(File.Exists(kept));
        });

        [Fact]
        public Task AKeyThePhoneKeepsSigns() => Phone.Run(async phone =>
        {
            var disk = await Open(phone);
            var page = Signer(phone);
            phone.Host.Keyed = Fixtures.PhoneKey();
            phone.Tap(phone.App.Kit.W["Phone_SignFromPhone"]);
            await page.Choosing;
            phone.Settle();
            Assert.True(phone.Shows("Phone Signer"));
            await Sign(phone, page);
            var signature = Assert.Single(SignaturesIn(disk.Bytes));
            Assert.Equal("Phone Signer", signature.SignerName);
            Assert.True(Holds(disk.Bytes, signature));
        });

        [Fact]
        public Task WithoutAStoreThereIsNoChoiceForIt() => Phone.Run(async phone =>
        {
            phone.Host.HasKeyChain = false;
            await Open(phone);
            Signer(phone);
            Assert.Null(phone.Named(phone.App.Kit.W["Phone_SignFromPhone"]));
        });

        [Fact]
        public Task SigningWithoutACertificateSaysSo() => Phone.Run(async phone =>
        {
            var disk = await Open(phone);
            var page = Signer(phone);
            await Sign(phone, page);
            Assert.True(phone.Shows(phone.App.Kit.W["Sign_ChooseCert"]));
            Assert.Empty(SignaturesIn(disk.Bytes));
        });

        [Fact]
        public Task AWrongPasswordIsAskedAgain() => Phone.Run(async phone =>
        {
            await Open(phone);
            var page = Signer(phone);
            await FromFile(phone, page, password: "nope");
            for (int i = 0; i < 200 && !phone.Shows(phone.App.Kit.W["Protection_ReasonWrongPassword"]); i++) { await Task.Delay(25); phone.Settle(); }
            Assert.True(phone.Shows(phone.App.Kit.W["Protection_ReasonWrongPassword"]));
            await Answer(phone, "hunter2", () => page.Choosing);
            Assert.True(phone.Shows("Test Signer"));
        });

        [Fact]
        public Task TheCertificateFileIsKeptButItsPasswordIsNot() => Phone.Run(async phone =>
        {
            var disk = await Open(phone);
            var page = Signer(phone);
            await FromFile(phone, page);
            await Sign(phone, page);
            page = Signer(phone);
            Assert.True(phone.Shows("Test Signer"));
            Assert.True(phone.Shows("Me.pfx"));
            phone.Tap(phone.App.Kit.W["Sign_Sign"]);
            await Answer(phone, "hunter2", () => page.Signing);
            await phone.Done();
            Assert.Equal(2, SignaturesIn(disk.Bytes).Count(s => s.IsSigned));
        });

        [Fact]
        public Task TheSignaturesInTheFileAreListed() => Phone.Run(async phone =>
        {
            await Open(phone);
            var page = Signer(phone);
            await FromFile(phone, page);
            await Sign(phone, page);
            Signer(phone);
            phone.Picture("sign-listed");
            // Made by itself, so nobody vouches for it.
            Assert.True(phone.Shows(phone.App.Kit.W["Panel_SigNotTrusted"]));
            Assert.False(phone.Shows(phone.App.Kit.W["Panel_SigInvalid"]));
            Assert.True(phone.Shows(phone.App.Kit.W["Sig_Signatures"]));
        });

        [Fact]
        public Task AVisibleSignatureShowsInItsCorner() => Phone.Run(async phone =>
        {
            var disk = await Open(phone);
            phone.App.Viewer!.GoTo(1);
            var page = Signer(phone);
            await FromFile(phone, page);
            phone.Tap(phone.App.Kit.W["Sign_VisibleAppearance"]);
            phone.Choose(phone.App.Kit.W.Short("Sign_Position"), phone.App.Kit.W["Sign_BottomLeft"]);
            phone.Picture("sign-visible");
            await Sign(phone, page);
            var file = PdfFile.Open(disk.Bytes, "check");
            var picture = file.Render(1, 300, CancellationToken.None);
            bool Inked(double x, double y)
            {
                int px = (int)(x * picture.Width), py = (int)(y * picture.Height), at = (py * picture.Width + px) * 4;
                return picture.Pixels[at] < 200;
            }
            // Text in the bottom left of the second page, which is letter sized and not turned.
            bool any = false;
            for (double x = 0.07; x < 0.4 && !any; x += 0.01)
                for (double y = 0.87; y < 0.95 && !any; y += 0.005)
                    any = Inked(x, y);
            Assert.True(any);
            Assert.Equal(1, Assert.Single(SignaturesIn(disk.Bytes)).IsSigned ? 1 : 0);
        });

        // Where the last signature is, in the page's own points.
        private static PdfFormWidgetInfo Widget(byte[] bytes, int page) =>
            PdfFormWidgetReader.ReadPage(PdfDocument.Open(bytes), page).Last(w => w.FieldKind == PdfFormFieldKind.Signature);

        [Fact]
        public Task AVisibleSignatureIsDraggedAndSizedWithAFinger() => Phone.Run(async phone =>
        {
            var disk = await Open(phone);
            var w = phone.App.Kit.W;
            var page = Signer(phone);
            await FromFile(phone, page);
            phone.Tap(w["Sign_VisibleAppearance"]);
            await page.Drawing;
            phone.Find(w["Sign_ByHand"]).BringIntoView();
            phone.Picture("sign-preview");
            phone.Tap(w["Sign_ByHand"]);
            var place = Assert.IsType<PlacePage>(phone.App.Front);
            phone.Tap(w["Kb_NextPage"]);
            Assert.Equal(1, place.Index);
            var stage = phone.Bounds(phone.Named(w["Phone_PlaceHint"])!);
            var before = place.Part;
            Point At(double x, double y)
            {
                // The page is as wide as the stage or as tall, and in the middle of it.
                double scale = Math.Min(stage.Width / 612, stage.Height / 792);
                return new(stage.Center.X + (x - 0.5) * 612 * scale, stage.Center.Y + (y - 0.5) * 792 * scale);
            }
            phone.Drag(At(before.Center.X, before.Center.Y), At(before.Center.X - 0.3, before.Center.Y - 0.4));
            phone.Drag(At(place.Part.Right, place.Part.Bottom), At(place.Part.Right + 0.15, place.Part.Bottom + 0.08));
            var part = place.Part;
            Assert.Equal(before.X - 0.3, part.X, 1);
            Assert.True(part.Width > before.Width + 0.1 && part.Height > before.Height + 0.05, $"{before} to {part}");
            await Task.Delay(300);
            phone.Picture("sign-place");
            // Never smaller than a signature can be read.
            phone.Drag(At(part.Right, part.Bottom), At(part.X, part.Y));
            Assert.Equal(72, place.Part.Width * 612, 0);
            Assert.Equal(36, place.Part.Height * 792, 0);
            phone.Drag(At(place.Part.Right, place.Part.Bottom), At(part.Right, part.Bottom));
            part = place.Part;
            phone.Tap(w["Btn_OK"]);
            Assert.Same(page, phone.App.Front);
            Assert.True(phone.Shows(w["Sign_ByHand"]));
            await page.Drawing;
            phone.Find(w["Sign_ByHand"]).BringIntoView();
            phone.Picture("sign-placed");

            await Sign(phone, page);
            Assert.True(Holds(disk.Bytes, Assert.Single(SignaturesIn(disk.Bytes))));
            var widget = Widget(disk.Bytes, 1);
            Assert.Equal(part.X * 612, widget.Left, 0);
            Assert.Equal(792 - part.Bottom * 792, widget.Bottom, 0);
            Assert.Equal(part.Width * 612, widget.Right - widget.Left, 0);
        });

        [Fact]
        public Task ASavedLookBringsBackTheWordsTheSizeAndTheHandwriting() => Phone.Run(async phone =>
        {
            var disk = await Open(phone);
            var w = phone.App.Kit.W;
            var store = new SignatureStore(phone.Host);
            var hand = new Signature
            {
                Name = "Hand", StrokeWidth = 6, CanvasWidth = 300, CanvasHeight = 100, InkColor = 0xFF1F4FBF,
                Strokes = [[.. Enumerable.Range(0, 40).Select(i => new Signature.Spot { X = 10 + i * 7, Y = 50 + 35 * Math.Sin(i / 3.0) })]],
            };
            store.Save([hand]);
            phone.App.Viewer!.GoTo(1);
            var page = Signer(phone);
            await FromFile(phone, page);
            phone.Tap(w["Sign_VisibleAppearance"]);
            ((TextBox)phone.Find(w["Sign_AppearanceText"])).Text = "Signed: {name}";
            phone.Choose(w["Sign_FontSize"], "12");
            phone.Tap(w["Sign_Hand"] + ", " + w["FieldBorder_None"]);
            Assert.IsType<SignaturesPage>(phone.App.Front);
            phone.Tap(w["Lbl_Signature"]);
            Assert.Same(page, phone.App.Front);
            phone.Tap(w["Sign_LookSave"]);
            ((TextBox)phone.Named(w["Sign_LookSave"])!).Text = "Contracts";
            phone.Tap(w["Btn_Save"]);
            await page.Saving;
            phone.Settle();
            phone.Find(w["Sign_LookSave"]).BringIntoView();
            phone.Picture("sign-look");
            Assert.True(phone.Shows("Contracts"));
            phone.App.Close(page);
            phone.App.Viewer!.GoTo(1);

            page = Signer(phone);
            await FromFile(phone, page);
            phone.Tap(w["Sign_VisibleAppearance"]);
            Assert.NotEqual("Signed: {name}", ((TextBox)phone.Find(w["Sign_AppearanceText"])).Text);
            phone.Choose(w["Sign_Look"], "Contracts");
            Assert.Equal("Signed: {name}", ((TextBox)phone.Find(w["Sign_AppearanceText"])).Text);
            await Sign(phone, page);
            var file = PdfFile.Open(disk.Bytes, "check");
            var size = file.Pages[1];
            var picture = file.Render(1, (int)size.Width, CancellationToken.None);
            var box = Widget(disk.Bytes, 1);
            int blue = 0;
            for (int at = 0; at < picture.Pixels.Length; at += 4) if (picture.Pixels[at] > 150 && picture.Pixels[at + 2] < 90) blue++;
            Assert.True(blue > 40, $"{blue} blue pixels of handwriting");
            // The words are beside it, dark and in the right half of the signature.
            int dark = 0;
            for (int y = (int)(size.Height - box.Top) + 4; y < size.Height - box.Bottom - 4; y++) for (int x = (int)(box.Left + box.Right) / 2; x < box.Right - 4; x++)
            {
                int at = (y * picture.Width + x) * 4;
                if (picture.Pixels[at] < 110 && picture.Pixels[at + 1] < 110 && picture.Pixels[at + 2] < 110) dark++;
            }
            Assert.True(dark > 40, $"{dark} dark pixels of words");

            // The look that was signed with is there next time, and it still works without the handwriting.
            store.Save([]);
            page = Signer(phone);
            Assert.True(phone.Shows("Contracts"));
            Assert.NotNull(phone.Named(w["Sign_Hand"] + ", " + w["FieldBorder_None"]));
            phone.Tap(w["Ctx_BmDelete"]);
            Assert.False(phone.Shows("Contracts"));
        });

        // The first page is narrower than the smallest signature, so the signature on it is too.
        [Theory]
        [InlineData(60, 400)]
        [InlineData(612, 792)]
        public Task ALookOfTheSmallestSizeIsKept(double across, double down) => Phone.Run(async phone =>
        {
            await phone.Open(new Disk("Small.pdf", new KillerPdf.Engine.Authoring.PdfDocumentBuilder().AddBlankPage(across, down).Build(), "key-small").Picked);
            var w = phone.App.Kit.W;
            var page = Signer(phone);
            phone.Tap(w["Sign_VisibleAppearance"]);
            await page.Drawing;
            phone.Tap(w["Sign_ByHand"]);
            var place = Assert.IsType<PlacePage>(phone.App.Front);
            var stage = phone.Bounds(phone.Named(w["Phone_PlaceHint"])!);
            double scale = Math.Min(stage.Width / across, stage.Height / down);
            Point At(double x, double y) => new(stage.Center.X + (x - 0.5) * across * scale, stage.Center.Y + (y - 0.5) * down * scale);
            var part = place.Part;
            phone.Drag(At(part.Center.X, part.Center.Y), At(part.Center.X - 0.137, part.Center.Y - 0.211));
            part = place.Part;
            phone.Drag(At(part.Right, part.Bottom), At(part.X, part.Y));
            phone.Tap(w["Btn_OK"]);
            phone.Tap(w["Sign_LookSave"]);
            ((TextBox)phone.Named(w["Sign_LookSave"])!).Text = "Small";
            phone.Tap(w["Btn_Save"]);
            await page.Saving;
            var kept = Assert.Single(new SignatureLooks(Path.Combine(phone.Host.DataFolder, SignatureLooks.FileName)).All());
            Assert.Equal((72d, 36d), (kept.Width, kept.Height));
        });

        [Fact]
        public Task ACertifiedDocumentShowsTheSignatureInItsField() => Phone.Run(async phone =>
        {
            var disk = new Disk("Contract.pdf", WithEmptyField(), "key-contract");
            await phone.Open(disk.Picked);
            var w = phone.App.Kit.W;
            var page = Signer(phone);
            await FromFile(phone, page);
            phone.Choose(w["Sign_Kind"], w["Sign_CertifyForms"]);
            await Sign(phone, page);

            page = Signer(phone);
            await FromFile(phone, page);
            phone.Tap(w["Sign_VisibleAppearance"]);
            await page.Drawing;
            Assert.Null(phone.Named(w["Sign_ByHand"]));
            Assert.False(phone.Shows(w["Sign_BottomRight"]));
            phone.Picture("sign-infield");
            await Sign(phone, page);
            var approval = SignaturesIn(disk.Bytes).Single(s => s.FieldName == "approval");
            Assert.True(approval.IsSigned && Holds(disk.Bytes, approval));
            var picture = PdfFile.Open(disk.Bytes, "check").Render(0, 612, CancellationToken.None);
            int dark = 0;
            for (int y = 735; y < 770; y++) for (int x = 24; x < 176; x++) if (picture.Pixels[(y * picture.Width + x) * 4] < 120) dark++;
            Assert.True(dark > 20, $"{dark} dark pixels in the field");
        });

        // Arabic letters join, which the PDF engine leaves to the system. The third page is turned.
        [Fact]
        public Task ArabicWordsAreWrittenByTheSystem() => Phone.Run(async phone =>
        {
            var disk = new Disk("Three.pdf", Fixtures.ThreePages(), "key-three");
            await phone.Open(disk.Picked);
            phone.App.Viewer!.GoTo(2);
            var w = phone.App.Kit.W;
            var page = Signer(phone);
            phone.Host.Keyed = Fixtures.PhoneKey();
            phone.Tap(w["Phone_SignFromPhone"]);
            await page.Choosing;
            phone.Tap(w["Sign_VisibleAppearance"]);
            await page.Drawing;
            phone.Tap(w["Sign_ByHand"]);
            await Task.Delay(300);
            phone.Picture("sign-arabic");
            phone.Tap(w["Btn_OK"]);
            await Sign(phone, page);
            var file = PdfFile.Open(disk.Bytes, "check");
            Assert.Equal(2, Enumerable.Range(0, 3).Single(p => PdfFormWidgetReader.ReadPage(file.Document, p).Count > 0));
            // Smooth letters: many of their pixels are neither ink nor paper.
            var words = SignatureFace.Picture(240, 84, new VisibleLook("موقّع رقميًا بواسطة", 14, _ => null, null, SignatureWords.Shape), 960);
            int ink = 0, edge = 0;
            for (int y = 16; y < words.Height - 16; y++) for (int x = 16; x < words.Width - 16; x++)
            {
                int gray = words.Pixels.Span[(y * words.Width + x) * 4];
                if (gray < 60) ink++; else if (gray < 220) edge++;
            }
            Assert.True(ink > 300 && edge > ink / 5, $"{ink} pixels of ink, {edge} at its edges");
            var viewer = phone.App.Viewer!;
            viewer.GoTo(2);
            await phone.Done();
            phone.Picture("sign-arabic-signed");
        }, 360, 720, "Ar");

        private static byte[] WithEmptyField() =>
            new KillerPdf.Engine.Authoring.PdfDocumentBuilder().AddBlankPage().AddSignatureField(0, "approval", 20, 20, 160, 40).Build();

        [Fact]
        public Task CertifyingWritesItsLevelAndLeavesTheEmptyFieldForTheNextSigner() => Phone.Run(async phone =>
        {
            var disk = new Disk("Contract.pdf", WithEmptyField(), "key-contract");
            await phone.Open(disk.Picked);
            var w = phone.App.Kit.W;
            var page = Signer(phone);
            await FromFile(phone, page);
            phone.Choose(w["Sign_Kind"], w["Sign_CertifyForms"]);
            Assert.True(phone.Shows(w["Sign_FieldNote"]));
            Assert.Null(phone.Named(w["Sign_Lock"]));
            Assert.True(phone.Shows(w["Sign_Kind"]));
            phone.Picture("sign-certify");
            await Sign(phone, page);
            Assert.Equal(KillerPdf.Engine.Authoring.PdfSignatureCertificationPermission.FormFillingAndSignatures, PdfSignatureReader.ReadCertificationPermission(PdfDocument.Open(disk.Bytes)));
            Assert.False(SignaturesIn(disk.Bytes).Single(s => s.FieldName == "approval").IsSigned);

            page = Signer(phone);
            Assert.True(phone.Shows(w["Sign_AlreadyCertified"]));
            phone.Tap(w["Sign_Sign"]);
            await Answer(phone, "hunter2", () => page.Signing);
            await phone.Done();
            Assert.All(SignaturesIn(disk.Bytes), signature => Assert.True(signature.IsSigned && Holds(disk.Bytes, signature)));
        });

        [Theory]
        [InlineData("SlSI")]
        [InlineData("TrTR")]
        [InlineData("RuRU")]
        [InlineData("HeIL")]
        public Task TheLongestSignatureTypeFits(string language) => Phone.Run(async phone =>
        {
            await Open(phone);
            var w = phone.App.Kit.W;
            Signer(phone);
            phone.Choose(w["Sign_Kind"], w["Sign_CertifyForms"]);
            phone.Picture("sign-certify-" + language);
            var words = phone.App.GetVisualDescendants().OfType<TextBlock>().Single(t => t.IsEffectivelyVisible && t.Text == w["Sign_CertifyForms"]);
            Assert.True(phone.Bounds(words).Left >= 0 && phone.Bounds(words).Right <= 360);
            Assert.DoesNotContain(words.TextLayout.TextLines, line => line.HasCollapsed || line.HasOverflowed);
        }, 360, 720, language);

        [Fact]
        public Task ALockedDocumentSaysWhyItCannotBeSigned() => Phone.Run(async phone =>
        {
            var disk = await Open(phone);
            var w = phone.App.Kit.W;
            var page = Signer(phone);
            await FromFile(phone, page);
            phone.Tap(w["Sign_Lock"]);
            Assert.True(phone.Shows(w["Sign_ClosedNote"]));
            await Sign(phone, page);
            byte[] locked = disk.Bytes;
            Assert.Equal(KillerPdf.Engine.Authoring.PdfSignatureLockPermission.NoChanges, Assert.Single(SignaturesIn(locked)).FieldLockPermission);

            // The check mark is dim and does nothing for a signature that can't be made.
            page = Signer(phone);
            phone.Picture("sign-locked");
            Assert.True(phone.Shows(w["Sign_Closed"]));
            var sign = phone.Find(w["Sign_Sign"]);
            Assert.False(sign.IsEffectivelyEnabled);
            Assert.True(sign.Opacity < 1);
            await page.Signing;
            Assert.Null(phone.Named("Password"));
            Assert.Equal(locked, disk.Bytes);
        });

        [Theory]
        [InlineData("Dark", null, 360, 720)]
        [InlineData("Light", null, 360, 720)]
        [InlineData("98SE", null, 360, 720)]
        [InlineData("Dark", "HeIL", 360, 720)]
        [InlineData("Dark", null, 720, 360)]
        public Task TheSigningScreenFitsEverywhere(string theme, string? language, double width, double height) => Phone.Run(async phone =>
        {
            Settings.Set("Theme", theme);
            phone.App.Restyle();
            await Open(phone);
            var page = Signer(phone);
            phone.Host.Keyed = Fixtures.PhoneKey();
            phone.Tap(phone.App.Kit.W["Phone_SignFromPhone"]);
            await page.Choosing;
            phone.Tap(phone.App.Kit.W["Sign_VisibleAppearance"]);
            phone.Picture($"sign-{theme}-{language ?? "en"}-{width}x{height}");
            Assert.True(phone.Bounds(phone.Find(phone.App.Kit.W["Sign_Sign"])).Right <= width + 0.5);
        }, width, height, language);
    }
}
