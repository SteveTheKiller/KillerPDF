using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>Save writes over the file it came from. Where that cannot be written, it asks where to put a
    /// copy instead. A document with changes asks before it is closed or another takes its place.</summary>
    public sealed class SaveTests
    {
        private static readonly byte[] Three = Fixtures.ThreePages();

        private static async Task<Disk> OpenWritable(Phone phone, string name = "Report.pdf", byte[]? bytes = null)
        {
            var disk = new Disk(name, bytes ?? Three, "key-" + name);
            await phone.Open(disk.Picked);
            return disk;
        }

        private static int PagesIn(byte[] bytes, string? password = null) =>
            PdfFile.Open(bytes, "check", password).Pages.Count;

        [Fact]
        public Task SaveWritesOverTheFileItCameFrom() => Phone.Run(async phone =>
        {
            var disk = await OpenWritable(phone);
            phone.App.Reading!.Changed = true;
            await phone.App.Save();
            phone.Settle();
            Assert.Equal(1, disk.Writes);
            Assert.Equal(3, PagesIn(disk.Bytes));
            Assert.False(phone.App.Reading!.Changed);
            Assert.Equal(0, phone.Host.SaveAsks);
            Assert.True(phone.Shows(phone.App.Kit.W.Of("St_Saved", "Report.pdf")));
        });

        [Fact]
        public Task SavingWithoutChangesWritesTheFileAsItWas() => Phone.Run(async phone =>
        {
            var disk = await OpenWritable(phone);
            await phone.App.Save();
            Assert.Equal(Three, disk.Bytes);
        });

        // Android may hand over a file at a size that the new one is smaller than. What is left of the old
        // one must not stay behind it.
        [Fact]
        public Task AShorterFileLeavesNothingOfTheOldOneBehind() => Phone.Run(async phone =>
        {
            var disk = await OpenWritable(phone);
            disk.Bytes = [.. Three, .. new byte[50_000]];
            var saving = phone.App.Save();
            await Asked(phone);
            phone.Tap(phone.App.Kit.W["Btn_Replace"]);
            Assert.True(await saving);
            Assert.Equal(Three, disk.Bytes);
        });

        private static async Task Asked(Phone phone)
        {
            for (int i = 0; i < 100 && !phone.Shows(phone.App.Kit.W["Btn_Replace"]); i++) { await Task.Delay(20); phone.Settle(); }
            Assert.True(phone.Shows(phone.App.Kit.W["Btn_Replace"]));
        }

        // Another app can write the file while it is open here. That version is never replaced unasked.
        [Theory]
        [InlineData("Btn_CancelDlg")]
        [InlineData("KS_SaveAs")]
        [InlineData("Btn_Replace")]
        public Task AFileChangedByAnotherAppIsNotReplacedUnasked(string answer) => Phone.Run(async phone =>
        {
            var disk = await OpenWritable(phone);
            byte[] theirs = Fixtures.Many(5);
            disk.Bytes = theirs;
            var copy = new Disk("Copy.pdf", [], "key-copy");
            phone.Host.SaveTo = copy;
            phone.App.Reading!.Changed = true;
            var saving = phone.App.Save();
            await Asked(phone);
            phone.Picture("save-conflict");
            phone.Tap(phone.App.Kit.W[answer]);
            Assert.Equal(answer != "Btn_CancelDlg", await saving);
            phone.Settle();
            Assert.Equal(answer == "Btn_Replace" ? Three : theirs, disk.Bytes);
            Assert.Equal(answer == "KS_SaveAs" ? Three : [], copy.Bytes);
            Assert.Equal(answer == "Btn_CancelDlg", phone.App.Reading!.Changed);
            // Once it was replaced, it is this document's file again, and nothing is asked.
            if (answer != "Btn_Replace") return;
            phone.App.Reading.Changed = true;
            Assert.True(await phone.App.Save());
        });

        // Some apps let a file be written but not read again. Then there is nothing to compare with.
        [Fact]
        public Task AFileThatCanNoLongerBeReadIsWrittenAsBefore() => Phone.Run(async phone =>
        {
            var disk = await OpenWritable(phone);
            disk.Unreadable = true;
            Assert.True(await phone.App.Save());
            Assert.Equal(1, disk.Writes);
            phone.Host.Problems.Clear();
        });

        [Fact]
        public Task AFileThatCannotBeWrittenIsSavedAsACopy() => Phone.Run(async phone =>
        {
            await phone.Open(Fixtures.Hand("Mail.pdf", Three, "key-mail"));
            var copy = new Disk("Mail copy.pdf", [], "key-copy");
            phone.Host.SaveTo = copy;
            phone.App.Reading!.Changed = true;
            await phone.App.Save();
            phone.Settle();
            Assert.Equal(1, phone.Host.SaveAsks);
            Assert.Equal("Mail.pdf", phone.Host.Suggested);
            Assert.Equal(3, PagesIn(copy.Bytes));
            Assert.Equal("Mail copy.pdf", phone.App.Reading!.File.Name);
            Assert.False(phone.App.Reading.Changed);
            Assert.Contains(Recents.All, r => r.Bookmark == "key-copy");
            Assert.True(phone.Shows("Mail copy.pdf"));
        });

        [Fact]
        public Task AWriteThatFailsIsSavedAsACopy() => Phone.Run(async phone =>
        {
            var disk = await OpenWritable(phone);
            disk.Fails = true;
            var copy = new Disk("Elsewhere.pdf", [], "key-else");
            phone.Host.SaveTo = copy;
            await phone.App.Save();
            Assert.Equal(1, phone.Host.SaveAsks);
            Assert.Equal(Three, copy.Bytes);
            // The failed write over the original is not swallowed: it is kept for the log.
            Assert.IsType<UnauthorizedAccessException>(Assert.Single(phone.Host.Problems));
            phone.Host.Problems.Clear();
        });

        [Fact]
        public Task SaveAsThatIsCalledOffChangesNothing() => Phone.Run(async phone =>
        {
            await phone.Open(Fixtures.Hand("Mail.pdf", Three));
            phone.App.Reading!.Changed = true;
            phone.Host.SaveTo = null;
            await phone.App.Save();
            Assert.True(phone.App.Reading!.Changed);
            Assert.Equal("Mail.pdf", phone.App.Reading.File.Name);
        });

        [Fact]
        public Task SaveAsAlwaysAsksWhere() => Phone.Run(async phone =>
        {
            var disk = await OpenWritable(phone);
            var copy = new Disk("Second.pdf", [], "key-second");
            phone.Host.SaveTo = copy;
            await phone.App.SaveAs();
            Assert.Equal(0, disk.Writes);
            Assert.Equal(Three, copy.Bytes);
            Assert.Equal("Second.pdf", phone.App.Reading!.File.Name);
        });

        [Fact]
        public Task ALockedFileStaysLockedWhenSaved() => Phone.Run(async phone =>
        {
            var locked = Fixtures.ThreePages(password: Fixtures.Locked);
            var disk = new Disk("Locked.pdf", locked, "key-locked");
            phone.Host.Next = disk.Picked;
            phone.Settle();
            phone.Tap(phone.App.Kit.W.Name("TT_Open"));
            for (int i = 0; i < 200 && phone.Named("Password") is not Avalonia.Controls.TextBox; i++) { await Task.Delay(25); phone.Settle(); }
            ((Avalonia.Controls.TextBox)phone.Named("Password")!).Text = "hunter2";
            phone.Tap(phone.App.Kit.W["Btn_Open"]);
            await phone.Done();
            phone.App.Reading!.Changed = true;
            await phone.App.Save();
            Assert.Throws<PasswordNeeded>(() => PdfFile.Open(disk.Bytes, "check"));
            Assert.Equal(3, PagesIn(disk.Bytes, "hunter2"));
        });

        [Fact]
        public Task KeysSaveAndSaveAs() => Phone.Run(async phone =>
        {
            var disk = await OpenWritable(phone);
            phone.Key(Avalonia.Input.Key.S, Avalonia.Input.RawInputModifiers.Control);
            await phone.App.Saving;
            Assert.Equal(1, disk.Writes);
            phone.Host.SaveTo = null;
            phone.Key(Avalonia.Input.Key.S, Avalonia.Input.RawInputModifiers.Control | Avalonia.Input.RawInputModifiers.Shift);
            await phone.App.Saving;
            Assert.Equal(1, phone.Host.SaveAsks);
        });

        [Fact]
        public Task TheToolsHaveSaveAndSaveAs() => Phone.Run(async phone =>
        {
            var disk = await OpenWritable(phone);
            void Tools()
            {
                phone.App.Viewer!.ShowPanel(true);
                phone.App.Viewer.Panel.Choose(PanelMode.Tools, slide: false);
                phone.Settle();
            }
            Tools();
            phone.Picture("panel-tools-save");
            phone.Tap(phone.App.Kit.W.Name("TT_Save"));
            await phone.App.Saving;
            Assert.Equal(1, disk.Writes);
            Tools();
            Assert.NotNull(phone.Named(phone.App.Kit.W.Name("TT_SaveAs")));
        });

        // ---- Changes are not lost by accident ----

        [Fact]
        public Task ClosingWithChangesAsksAndDontSaveCloses() => Phone.Run(async phone =>
        {
            var disk = await OpenWritable(phone);
            phone.App.Reading!.Changed = true;
            phone.App.CloseDocument();
            phone.Settle();
            Assert.True(phone.Shows(phone.App.Kit.W["Dlg_UnsavedClose"]));
            Assert.NotNull(phone.App.Reading);
            phone.Picture("save-unsaved-close");
            phone.Tap(phone.App.Kit.W["Btn_DontSave"]);
            Assert.Null(phone.App.Reading);
            Assert.Equal(0, disk.Writes);
        });

        [Fact]
        public Task ClosingWithChangesCanSaveFirst() => Phone.Run(async phone =>
        {
            var disk = await OpenWritable(phone);
            phone.App.Reading!.Changed = true;
            phone.App.CloseDocument();
            phone.Settle();
            phone.Tap(phone.App.Kit.W["Btn_Save"]);
            await phone.App.Saving;
            phone.Settle();
            Assert.Equal(1, disk.Writes);
            Assert.Null(phone.App.Reading);
        });

        // Save As called off from the question keeps the document open: nothing was saved.
        [Fact]
        public Task ASaveThatIsCalledOffKeepsTheDocumentOpen() => Phone.Run(async phone =>
        {
            await phone.Open(Fixtures.Hand("Mail.pdf", Three));
            phone.App.Reading!.Changed = true;
            phone.Host.SaveTo = null;
            phone.App.CloseDocument();
            phone.Settle();
            phone.Tap(phone.App.Kit.W["Btn_Save"]);
            await phone.App.Saving;
            phone.Settle();
            Assert.NotNull(phone.App.Reading);
        });

        [Fact]
        public Task BackOnTheQuestionKeepsTheDocument() => Phone.Run(async phone =>
        {
            await OpenWritable(phone);
            phone.App.Reading!.Changed = true;
            Assert.True(phone.App.Back());
            phone.Settle();
            Assert.True(phone.Shows(phone.App.Kit.W["Dlg_UnsavedClose"]));
            Assert.True(phone.App.Back());
            phone.Settle();
            Assert.False(phone.Shows(phone.App.Kit.W["Dlg_UnsavedClose"]));
            Assert.NotNull(phone.App.Viewer);
        });

        // A file sent from another app while one with changes is open.
        [Fact]
        public Task AnotherDocumentAsksBeforeItTakesThePlace() => Phone.Run(async phone =>
        {
            await OpenWritable(phone);
            phone.App.Reading!.Changed = true;
            var arriving = phone.App.Load(Fixtures.Hand("Sent.pdf", Fixtures.Many(2)));
            phone.Settle();
            Assert.True(phone.Shows(phone.App.Kit.W["Dlg_UnsavedClose"]));
            Assert.Equal("Report.pdf", phone.App.Reading!.File.Name);
            phone.Tap(phone.App.Kit.W["Btn_DontSave"]);
            await arriving;
            await phone.Done();
            Assert.Equal("Sent.pdf", phone.App.Reading!.File.Name);
        });

        [Fact]
        public Task AnotherDocumentWithoutChangesOpensStraightAway() => Phone.Run(async phone =>
        {
            await OpenWritable(phone);
            await phone.App.Load(Fixtures.Hand("Sent.pdf", Fixtures.Many(2)));
            await phone.Done();
            Assert.Equal("Sent.pdf", phone.App.Reading!.File.Name);
            Assert.Equal(2, phone.App.Viewer!.Slots.Count);
        });

        [Fact]
        public Task ACalledOffOpenLeavesASlowOneOpening() => Phone.Run(async phone =>
        {
            var held = new TaskCompletionSource();
            var slow = phone.App.Load(new Picked("Slow.pdf", async () =>
            {
                await held.Task;
                return new MemoryStream(Fixtures.Many(2), writable: false);
            }, null));
            phone.App.PickDocument = () => Task.FromResult<Picked?>(null);
            phone.App.Open();
            await phone.App.Opening;
            held.SetResult();
            await slow;
            await phone.Done();
            Assert.Equal("Slow.pdf", phone.App.Reading?.File.Name);
        });

        [Fact]
        public Task TheQuestionIsInHebrewToo() => Phone.Run(async phone =>
        {
            await phone.Open(Fixtures.Hand("ספר.pdf", Three));
            phone.App.Reading!.Changed = true;
            phone.App.CloseDocument();
            phone.Settle();
            phone.Picture("save-unsaved-hebrew");
            Assert.True(phone.Shows(phone.App.Kit.W["Dlg_UnsavedClose"]));
            Assert.DoesNotContain(phone.Texts(), t => t is "Save" or "Don't Save");
        }, language: "HeIL");
    }

    /// <summary>A file the system would let the app write: what it holds, how often it was written, and a
    /// write that can be made to fail.</summary>
    internal sealed class Disk(string name, byte[] bytes, string bookmark)
    {
        internal byte[] Bytes { get; set; } = bytes;
        internal int Writes { get; private set; }
        internal bool Fails { get; set; }
        internal bool Unreadable { get; set; }

        internal Picked Picked => new(name, () => Unreadable ? throw new UnauthorizedAccessException("No permission to read.")
            : Task.FromResult<Stream>(new MemoryStream(Bytes, writable: false)), bookmark, Write);

        // Like a content address opened for writing: it starts with what the file holds.
        private Task<Stream> Write()
        {
            if (Fails) throw new UnauthorizedAccessException("No permission to write.");
            var stream = new Written(this);
            stream.Write(Bytes);
            stream.Position = 0;
            return Task.FromResult<Stream>(stream);
        }

        private sealed class Written(Disk disk) : MemoryStream
        {
            protected override void Dispose(bool disposing)
            {
                if (disposing) { disk.Bytes = ToArray(); disk.Writes++; }
                base.Dispose(disposing);
            }

            public override ValueTask DisposeAsync()
            {
                Dispose(true);
                return ValueTask.CompletedTask;
            }
        }
    }
}
