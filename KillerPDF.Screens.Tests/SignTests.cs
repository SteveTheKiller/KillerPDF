using Avalonia.Controls;
using Avalonia.VisualTree;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Signing;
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
