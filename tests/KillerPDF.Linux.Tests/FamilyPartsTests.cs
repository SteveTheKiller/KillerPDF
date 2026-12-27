using Avalonia;
using Avalonia.Controls.Documents;
using Avalonia.Headless;
using Avalonia.Media;
using KillerFamily.Compat;
using KillerPDF.Controls;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;

namespace KillerPDF.Linux.Tests
{
    /// <summary>The parts every Killer app shares on Linux, as KillerPDF has them.</summary>
    public sealed class FamilyPartsTests
    {
        [Fact]
        public void TheIconInTheTitleBarIsNotMirrored() => Run(() =>
        {
            byte[] Drawn(FlowDirection reads)
            {
                var window = new Avalonia.Controls.Window { Width = 64, Height = 64, FlowDirection = reads, Content = new AppIcon { Source = AppIcon.Main, Width = 64, Height = 64 } };
                window.Show();
                Wait(100);
                using var picture = new MemoryStream();
                window.CaptureRenderedFrame()!.Save(picture, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
                window.Close();
                return picture.ToArray();
            }
            Assert.Equal(Drawn(FlowDirection.LeftToRight), Drawn(FlowDirection.RightToLeft));
        });

        /// <summary>The text around a link makes room for it once, and has to again when its words change with the language.</summary>
        [Fact]
        public void ALinkGetsTheRoomItsNewWordsNeed() => Run(() =>
        {
            var link = new Hyperlink { Text = "Help" };
            var line = new Avalonia.Controls.TextBlock{ TextWrapping = TextWrapping.Wrap };
            line.Inlines!.Add(new Run("See "));
            line.Inlines.Add(new InlineUIContainer(link));
            var window = new KillerFamily.Compat.Window { Width = 400, Height = 100, Content = line };
            window.Show();
            Wait(200);
            double before = link.Bounds.Width;
            link.Text = "Donaudampfschifffahrt";
            Wait(200);
            Assert.True(link.Bounds.Width > before * 2, $"The link had {before} and has {link.Bounds.Width}");
            Assert.True(link.Bounds.Width + 0.6 >= link.TextLayout.WidthIncludingTrailingWhitespace, "Its words are cut off");
            window.Close();
        });

        [Fact]
        public void ANetworkDriveIsListedWhereverItIsMounted() =>
            Assert.Equal(["/", "/home/me/music", "/srv/team files"], FileDialog.MountedPlaces(
                ["/dev/sda2 / ext4 rw 0 0", "//nas/music /home/me/music cifs rw 0 0", "nas:/team /srv/team\\040files nfs4 rw 0 0", "/dev/sda3 /home ext4 rw 0 0", "systemd-1 /srv/later autofs rw 0 0"],
                new Dictionary<string, string>(), device => device, "Local Disk").Select(place => place.Path));

        [Theory]
        [InlineData("smb-share:server=nas.local,share=music,user=me", "music (\u200Enas.local\u200E)")]
        [InlineData("sftp:host=pi,user=me", "pi")]
        [InlineData("nothing like that", null)]
        public void AShareOpenedInTheFileManagerGoesByItsName(string folder, string? name) => Assert.Equal(name, FileDialog.ShareName(folder));
    }
}
