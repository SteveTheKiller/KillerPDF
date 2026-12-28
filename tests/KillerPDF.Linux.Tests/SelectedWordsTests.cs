using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.VisualTree;
using KillerPDF.Controls;
using KillerPDF.Services;
using KillerPDF.Shell;
using Xunit;
using static KillerPDF.Linux.Tests.LinuxApp;
using PasswordBox = KillerFamily.Compat.PasswordBox;

namespace KillerPDF.Linux.Tests
{
    /// <summary>Selected words can be read in every theme, as on Windows, where a theme says how strongly its selection is
    /// drawn. Measured on what is drawn: the selection's color and the letter that stands out from it most.</summary>
    public sealed class SelectedWordsTests
    {
        private readonly List<string> _seen = [], _wrong = [];

        [Fact]
        public void InBoxesOfEveryKindInEveryThemeAndAccent() => Run(() =>
        {
            var window = new Window { Width = 320, Height = 60, ShowInTaskbar = false };
            window.Show();
            try
            {
                foreach (Theme theme in Enum.GetValues<Theme>())
                    foreach (Accent accent in ThemeManager.SupportsAccents(theme) ? Enum.GetValues<Accent>() : [Accent.Green])
                    {
                        ThemeManager.LoadDict(theme, accent);
                        foreach (var (kind, box) in new (string, TextBox)[]
                                 {
                                     ("text", new KillerFamily.Compat.TextBox { Text = "homeassistant" }), ("password", new PasswordBox { Password = "homeassistant" }),
                                     ("dialog text", With(UiKit.Field())), ("dialog password", With(UiKit.PasswordField())),
                                 })
                        {
                            box.Margin = new Thickness(8);
                            box.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top;
                            window.Content = new Grid { Background = (IBrush)Application.Current!.FindResource("BackgroundBrush")!, Children = { box } };
                            Wait(20);
                            Look(window, box, $"{theme} {accent} {kind}");
                        }
                    }
            }
            finally { window.Close(); ThemeManager.Apply(Theme.Dark); }
            Report("selected-words-boxes");

            static TextBox With(TextBox box) { box.Text = "homeassistant"; return box; }
        });

        [Fact]
        public void OnAPageInAFormAndInTheSearchBar() => Run(() =>
        {
            App.SetSetting("RememberChoiceLocked", "1");
            string path = Path.Combine(Folder, "selected-form.pdf");
            File.WriteAllBytes(path, Form());
            foreach (Theme theme in new[] { Theme.Dark, Theme.Black, Theme.Light, Theme.SE98 })
            {
                ThemeManager.Apply(theme);
                var window = new MainWindow([path]) { Width = 1200, Height = 800 };
                window.Show();
                Wait(2500);
                var viewer = window.GetVisualDescendants().OfType<PdfViewer>().Single(v => v.Name == "Viewer");
                try
                {
                    foreach (var box in viewer.GetVisualDescendants().OfType<TextBox>().Where(b => b.IsEffectivelyVisible && b.Text is "homeassistant" or "12345678").ToList())
                    {
                        if (box.FindAncestorOfType<CombTextBox>() is { } comb)
                        {
                            box.Focus(); box.SelectAll(); Wait(200);
                            // The cells draw the digits. The box's own would show a second time.
                            if (box.SelectionForegroundBrush is not ISolidColorBrush { Color.A: 0 }) _wrong.Add($"{theme} comb: its hidden digits show");
                            Look(window, comb, $"{theme} comb");
                        }
                        else Look(window, box, $"{theme} form {(box is PasswordBox ? "password" : "text")}");
                    }
                    window.Drive("search", "homeassistant");
                    Wait(500);
                    Look(window, ((KillerPDF.Features.IViewerHost)window).SearchBar!.GetVisualDescendants().OfType<TextBox>().First(b => b.Text == "homeassistant"), $"{theme} search");
                    viewer.PlaceTextBoxExt(new Point(60, 330), 0);
                    Wait(300);
                    viewer.ActiveTextBoxRef!.Text = "homeassistant";
                    Look(window, viewer.ActiveTextBoxRef, $"{theme} typed on the page");
                }
                finally
                {
                    // What is typed is kept first, or closing asks whether to save it.
                    viewer.CommitActiveTextBoxExt();
                    Wait(300);
                    viewer.IsDirtyRef = false;
                    foreach (var session in viewer.SessionsRef) session.IsDirty = false;
                    window.Close();
                }
            }
            ThemeManager.Apply(Theme.Dark);
            Assert.True(_seen.Count == 4 * 5, "looked at: " + string.Join("; ", _seen));
            Report("selected-words-page");
        });

        private void Look(Window window, Control box, string look)
        {
            if (box is TextBox text) { text.Focus(); text.SelectAll(); Wait(20); }
            using var picture = window.CaptureRenderedFrame()!;
            if (Environment.GetEnvironmentVariable("KP_LINUX_PNG_DIR") is { Length: > 0 } folder && (window is MainWindow || look.Contains("Green")))
                picture.Save(Path.Combine(folder, "selected-" + look.Replace(' ', '-') + ".png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            using var pixels = picture.Lock();
            // The start of the words, or all the cells.
            double reach = box is TextBox ? 4 : box.Bounds.Height / 3;
            Point start = box.TranslatePoint(new Point(10, box.Bounds.Height / 2 - reach), window)!.Value;
            Point end = box.TranslatePoint(new Point(box is TextBox ? 52 : box.Bounds.Width - 10, box.Bounds.Height / 2 + reach), window)!.Value;
            var seen = new Dictionary<Color, int>();
            for (int y = (int)start.Y; y < (int)end.Y; y++)
                for (int x = (int)start.X; x < (int)end.X; x++)
                {
                    int at = Marshal.ReadInt32(pixels.Address, y * pixels.RowBytes + x * 4);
                    byte low = (byte)at, green = (byte)(at >> 8), high = (byte)(at >> 16);
                    var color = pixels.Format == Avalonia.Platform.PixelFormat.Rgba8888 ? Color.FromRgb(low, green, high) : Color.FromRgb(high, green, low);
                    seen[color] = seen.GetValueOrDefault(color) + 1;
                }
            Color fill = seen.MaxBy(c => c.Value).Key, letter = seen.Keys.MaxBy(c => Contrast(c, fill));
            double contrast = Contrast(letter, fill);
            string line = string.Create(CultureInfo.InvariantCulture, $"{look}: {letter} on {fill} is {contrast:0.0} to 1");
            _seen.Add(line);
            if (contrast < 4.5) _wrong.Add(line);
        }

        private void Report(string name)
        {
            if (Environment.GetEnvironmentVariable("KP_LINUX_PNG_DIR") is { Length: > 0 } folder) File.WriteAllLines(Path.Combine(folder, name + ".txt"), _seen);
            Assert.True(_wrong.Count == 0, $"{_wrong.Count} of {_seen.Count} can't be read:\n" + string.Join("\n", _wrong));
        }

        private static double Contrast(Color one, Color other)
        {
            double a = Light(one), b = Light(other);
            return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
            static double Light(Color c) => 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
            static double Linear(byte v) => v / 255.0 is var s && s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        /// <summary>A page with a text field, a password field and one with a cell for each digit.</summary>
        private static byte[] Form()
        {
            static string Field(string name, int bottom, int flags, string value, string more = "") =>
                $"<</Type/Annot/Subtype/Widget/FT/Tx/T({name})/V({value})/Ff {flags}/F 4/Rect[40 {bottom} 240 {bottom + 24}]/DA(/Helv 14 Tf 0 g)/P 3 0 R/MK<</BC[.5 .5 .5]/BG[1 1 1]>>{more}>>";
            string[] objects =
            [
                "<</Type/Catalog/Pages 2 0 R/AcroForm<</Fields[5 0 R 6 0 R 7 0 R]/DR<</Font<</Helv 4 0 R>>>>/DA(/Helv 14 Tf 0 g)>>>>",
                "<</Type/Pages/Kids[3 0 R]/Count 1>>",
                "<</Type/Page/Parent 2 0 R/MediaBox[0 0 420 300]/Resources<</Font<</Helv 4 0 R>>>>/Annots[5 0 R 6 0 R 7 0 R]>>",
                "<</Type/Font/Subtype/Type1/BaseFont/Helvetica>>",
                Field("plain", 240, 0, "homeassistant"), Field("secret", 200, 1 << 13, "homeassistant"), Field("comb", 160, 1 << 24, "12345678", "/MaxLen 8"),
            ];
            var file = new StringBuilder("%PDF-1.7\n"); var table = new StringBuilder($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
            for (int i = 0; i < objects.Length; i++)
            {
                table.Append(CultureInfo.InvariantCulture, $"{file.Length:0000000000} 00000 n \n");
                file.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj{objects[i]}endobj\n");
            }
            int start = file.Length;
            return Encoding.ASCII.GetBytes(file.Append(table).Append(CultureInfo.InvariantCulture, $"trailer<</Size {objects.Length + 1}/Root 1 0 R>>\nstartxref\n{start}\n%%EOF").ToString());
        }
    }
}
