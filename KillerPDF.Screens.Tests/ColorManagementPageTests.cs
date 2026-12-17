using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.ColorManagement;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>The desktop's Color management on the phone: a printer profile brought in and the pages shown
    /// through it.</summary>
    public sealed class ColorManagementPageTests
    {
        // An RGB printer profile that converts both ways, on paper a little warmer than white, built as the engine's
        // printer conversion tests build theirs.
        private static byte[] Profile()
        {
            double[][] colorants = [[.4360747, .2225045, .0139322], [.3850649, .7168786, .0971045], [.1430804, .0606169, .7141733], [.90, .93, .70]];
            string[] xyzTags = ["rXYZ", "gXYZ", "bXYZ", "wtpt"];
            const int Gamma = 14;
            int tagCount = xyzTags.Length + 3, offset = 132 + tagCount * 12, size = offset + xyzTags.Length * 20 + Gamma;
            byte[] data = new byte[size];
            void Write32(int at, int value) => System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(at), value);
            Write32(0, size);
            data[8] = 4;
            "prtr"u8.CopyTo(data.AsSpan(12));
            "RGB "u8.CopyTo(data.AsSpan(16));
            "XYZ "u8.CopyTo(data.AsSpan(20));
            "acsp"u8.CopyTo(data.AsSpan(36));
            Write32(128, tagCount);
            int entry = 132;
            for (int index = 0; index < xyzTags.Length; index++, entry += 12, offset += 20)
            {
                System.Text.Encoding.ASCII.GetBytes(xyzTags[index]).CopyTo(data, entry);
                Write32(entry + 4, offset);
                Write32(entry + 8, 20);
                "XYZ "u8.CopyTo(data.AsSpan(offset));
                for (int channel = 0; channel < 3; channel++) Write32(offset + 8 + channel * 4, (int)Math.Round(colorants[index][channel] * 65536));
            }
            foreach (string curve in new[] { "rTRC", "gTRC", "bTRC" })
            {
                System.Text.Encoding.ASCII.GetBytes(curve).CopyTo(data, entry);
                Write32(entry + 4, offset);
                Write32(entry + 8, Gamma);
                entry += 12;
            }
            "curv"u8.CopyTo(data.AsSpan(offset));
            Write32(offset + 8, 1);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(offset + 12), 0x0233);
            return data;
        }

        private static async Task<ColorManagementPage> Open(Phone phone)
        {
            await phone.Open(new Disk("Doc.pdf", Fixtures.ThreePages(), "key-doc").Picked);
            phone.Settle();
            phone.App.Viewer!.ShowPanel(true);
            phone.Settle();
            phone.Tap(phone.App.Kit.W["Rail_DocumentTools"]);
            phone.Tap(phone.App.Kit.W["CM_Title"]);
            phone.Settle();
            return Assert.IsType<ColorManagementPage>(phone.App.Front);
        }

        [Fact]
        public Task AnImportedProfileProofsThePages() => Phone.Run(async phone =>
        {
            var page = await Open(phone);
            phone.App.PickAnyFile = () => Task.FromResult<Picked?>(new Disk("Press.icc", Profile(), "key-icc").Picked);
            phone.Tap(phone.App.Kit.W["CM_ImportProfile"]);
            await page.Importing;
            var entry = Assert.Single(page.Entries);
            Assert.Equal("Press", entry.Name);
            var file = phone.App.Reading!.File;
            byte[] plain = file.Render(0, 200, CancellationToken.None).Pixels;
            page.Choose(true, entry.ContentSha256, PdfRenderingIntent.AbsoluteColorimetric);
            phone.Settle();
            phone.Picture("color-management");
            await page.Apply();
            var proof = phone.App.Reading!.File.Proof;
            Assert.NotNull(proof);
            Assert.True(proof!.Enabled);
            Assert.Equal(entry.ContentSha256, proof.PrinterProfileSha256);
            // The paper white of the press is drawn, so the page looks different.
            Assert.NotEqual(plain, phone.App.Reading.File.Render(0, 200, CancellationToken.None).Pixels);
        });

        [Fact]
        public Task AOneWayProfileIsRefusedRatherThanShown() => Phone.Run(async phone =>
        {
            var page = await Open(phone);
            using var stream = typeof(PdfCmykViewingDefault).Assembly.GetManifestResourceStream("KillerPdf.Engine.ColorProfiles.CGATS001Compat-v2-micro.icc")!;
            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            phone.App.PickAnyFile = () => Task.FromResult<Picked?>(new Disk("Micro.icc", bytes, "key-icc").Picked);
            phone.Tap(phone.App.Kit.W["CM_ImportProfile"]);
            await page.Importing;
            page.Choose(true, page.Entries[0].ContentSha256, PdfRenderingIntent.RelativeColorimetric);
            await page.Apply();
            Assert.Same(page, phone.App.Front);
            Assert.Null(phone.App.Reading!.File.Proof);
            Assert.True(phone.Shows(phone.App.Kit.W["CM_ProfileUnavailable"]));
        });

        [Fact]
        public Task TheProofStaysThroughAChange() => Phone.Run(async phone =>
        {
            var page = await Open(phone);
            phone.App.PickAnyFile = () => Task.FromResult<Picked?>(new Disk("Press.icc", Profile(), "key-icc").Picked);
            phone.Tap(phone.App.Kit.W["CM_ImportProfile"]);
            await page.Importing;
            page.Choose(true, page.Entries[0].ContentSha256, PdfRenderingIntent.Perceptual);
            await page.Apply();
            var viewer = phone.App.Viewer!;
            await viewer.Change(f => KillerPdf.Engine.Documents.PdfNavigationMacro.Execute(
                KillerPdf.Engine.Documents.PdfNavigationMacro.TableOfContentsStep(2), f.Bytes).ToArray());
            Assert.True(phone.App.Reading!.File.Proof?.Enabled);
        });

        [Fact]
        public Task APresetIsSavedAndLoaded() => Phone.Run(async phone =>
        {
            var page = await Open(phone);
            page.Choose(true, null, PdfRenderingIntent.Saturation, gamut: true);
            phone.Tap(phone.App.Kit.W["CM_SavePreset"]);
            phone.Settle();
            ((Avalonia.Controls.TextBox)phone.Find(phone.App.Kit.W["CM_PresetName"])).Text = "Press check";
            phone.Tap(phone.App.Kit.W["DocInfo_Save"]);
            for (int i = 0; i < 200 && Proofing.Presets().GetPresets().Count == 0; i++) { await Task.Delay(10); phone.Settle(); }
            var preset = Assert.Single(Proofing.Presets().GetPresets());
            Assert.Equal("Press check", preset.Name);
            Assert.Equal(PdfRenderingIntent.Saturation, preset.Options.RenderingIntent);
            Assert.True(preset.GamutWarnings);
        });
    }
}
