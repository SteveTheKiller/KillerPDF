using Avalonia.Input;
using KillerPdf.Engine.Authoring;
using KillerPDF.Controls;
using KillerPDF.Shell;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;
using static KillerPDF.Linux.Tests.SaveGuardTests;

namespace KillerPDF.Linux.Tests
{
    /// <summary>A file that is open already and changed on the disk since: opening it again shows the new version in the
    /// same tab, at the same page and zoom, and never takes unsaved changes without a question.</summary>
    public sealed class ReloadTests
    {
        private static readonly byte[] Theirs = Pdf(6, 612);

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void OpeningItAgainShowsTheNewVersionWhereYouWere(bool inFront) => With("reload", 612, (window, viewer, path) =>
        {
            string other = Path.Combine(Folder, "reload-other.pdf");
            File.WriteAllBytes(other, Pdf(1, 612));
            viewer.SetTrueZoomExt(1.37);
            window.Drive("page", "3");
            Wait(600);
            var first = viewer.ActiveSessionExt!;
            viewer.OpenInNewTabExt(other);
            Wait(600);
            if (inFront) viewer.SwitchToTabExt(first);
            Wait(600);
            File.WriteAllBytes(path, Theirs);

            Assert.Empty(Answering(window, () => viewer.OpenInNewTabExt(path), _ => PhysicalKey.Escape));
            Wait(600);

            Assert.Equal(["guard-reload.pdf", "reload-other.pdf"], viewer.SessionsRef.Select(s => Path.GetFileName(s.OriginalFile)));
            Assert.Equal((6, 2), (viewer.ReadPageCountExt, viewer.CurrentPageIndex));
            Assert.Equal(1.37, viewer.TrueZoomLevelExt, 2);
            Assert.False(viewer.IsDirtyRef);
            // It is this tab's version now, so a save has nothing to ask.
            window.Drive("rotate", "90");
            Wait(500);
            Assert.Empty(Answering(window, () => window.Drive("save", ""), _ => PhysicalKey.Escape));
        }, pages: 4);

        [Theory]
        [InlineData(PhysicalKey.Enter)]
        [InlineData(PhysicalKey.Escape)]
        [InlineData(null)]
        public void WithUnsavedChangesItAsksFirst(PhysicalKey? answer) => With("reload-edited", 612, (window, viewer, path) =>
        {
            window.Drive("rotate", "90");
            Wait(500);
            File.WriteAllBytes(path, Theirs);

            Assert.Single(Answering(window, () => viewer.OpenInNewTabExt(path), _ => answer, "Str_Btn_Reload"));
            Wait(600);

            Assert.Single(viewer.SessionsRef);
            Assert.Equal((answer == null ? 6 : 2, answer != null), (viewer.ReadPageCountExt, viewer.IsDirtyRef));
        });

        [Fact]
        public void ANewDateAloneKeepsTheTab() => With("reload-date", 612, (window, viewer, path) =>
        {
            var before = viewer.SessionsRef.Single();
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(3));
            viewer.OpenInNewTabExt(path);
            Wait(300);
            Assert.Same(before, viewer.SessionsRef.Single());
        });

        // Half written by the other program: the version on screen stays.
        [Fact]
        public void AVersionThatCantBeOpenedLeavesTheOldOne() => With("reload-broken", 612, (window, viewer, path) =>
        {
            var before = viewer.SessionsRef.Single();
            File.WriteAllBytes(path, [.. "%PDF-1.7\n"u8]);
            Answering(window, () => viewer.OpenInNewTabExt(path), _ => PhysicalKey.Escape);
            Wait(600);
            Assert.Same(before, viewer.SessionsRef.Single());
            Assert.Equal(2, viewer.ReadPageCountExt);
        });

        // A protected file finishes opening in the background.
        [Fact]
        public void AProtectedVersionTakesTheTabTheSameWay() => With("reload-protected", 612, (window, viewer, path) =>
        {
            window.Drive("page", "2");
            Wait(400);
            var builder = new PdfDocumentBuilder().SetPasswordEncryption(new KillerPdf.Engine.Security.PdfPasswordEncryptionOptions
            {
                UserPassword = "", OwnerPassword = "owner-password"
            });
            for (int i = 0; i < 5; i++) builder.AddBlankPage(612, 792);
            File.WriteAllBytes(path, builder.Build());
            Answering(window, () => viewer.OpenInNewTabExt(path), _ => PhysicalKey.Escape);
            Rest();
            Assert.Single(viewer.SessionsRef);
            Assert.Equal((5, 1), (viewer.ReadPageCountExt, viewer.CurrentPageIndex));
        });
    }
}
