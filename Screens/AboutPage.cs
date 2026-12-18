using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;

namespace KillerPDF.Screens
{
    /// <summary>The app's icon and name, the desktop's sentence, the app's two sites, and who signed the APK
    /// that is installed, as in KillerNotes.</summary>
    internal sealed class AboutPage : Page
    {
        internal AboutPage(AppView app) : base(app)
        {
            var signature = app.Host.Signature;
            var sum = Code(W["About_Computing"]);
            var facts = new StackPanel { Spacing = 14, Children = { Fact(W["About_Version"], K.Text(app.Host.Version, 15, "PrimaryBrush")) } };
            facts.Children.Add(Fact(W["About_Publisher"], K.Text(signature?.Publisher ?? W["About_Unsigned"], 15)));
            if (signature is { } signed) facts.Children.Add(Fact(W["About_Thumbprint"], Code(signed.Thumbprint)));
            // The Windows app is an EXE and this one is an APK. The rest of the label is the same.
            if (app.Host.AppFile is { } file)
            {
                facts.Children.Add(Fact(W["About_ExeSha"].Replace("EXE", "APK", StringComparison.Ordinal), sum));
                _ = Sum(file, sum);
            }
            Child = Titled(W.Name("TT_About"), new StackPanel
            {
                Spacing = 14, Margin = new(0, 10, 0, 0),
                Children =
                {
                    new Viewbox
                    {
                        StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left,
                        Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 15, Children = { Kit.AppIcon(58), K.Wordmark(26) } },
                    },
                    Description(),
                    new StackPanel { Children = { Link("killerpdf.net"), Link("github.com/SteveTheKiller/KillerPDF") } },
                    new Border
                    {
                        Child = facts, Padding = new(14, 12), Background = K.P["TextFieldBrush"],
                        BorderBrush = K.P["InputBorderBrush"], BorderThickness = new(1), CornerRadius = K.P.Corner("PanelCornerRadius"),
                    },
                    Copyright(),
                },
            });
        }

        // The sentence of the desktop app without "for Windows", with Killer Tools in it as the same link.
        private TextBlock Description()
        {
            const string tools = "Killer Tools";
            string sentence = W["Phone_Tagline"];
            int at = sentence.IndexOf("{0}", StringComparison.Ordinal);
            string before = at >= 0 ? sentence[..at] : sentence, after = at >= 0 ? sentence[(at + 3)..] : "";
            var link = K.Button(K.Text(tools, 14.5, "PrimaryBrush", TextWrapping.NoWrap), tools, () => App.Browse("killertools.net"), 0);
            // A finger gets more than the line of text, and the lines stay as close as they are.
            (link.Padding, link.Margin) = (new(0, 10), new(0, -10));
            // Without this it would stand on the line like a picture.
            TextBlock.SetBaselineOffset(link, new FormattedText(tools, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Kit.Sans), 14.5, null).Baseline);
            var text = K.Text("", 14.5, "MutedTextBrush");
            text.Inlines = [new Run(before), new InlineUIContainer(link), new Run(after)];
            AutomationProperties.SetName(text, before + tools + after);
            return text;
        }

        private StackPanel Fact(string name, Control value) => new() { Spacing = 2, Children = { K.Text(name, 12, "DimTextBrush"), value } };

        // Letters and digits that mean the same in every language, so they always read from left to right.
        private TextBlock Code(string text)
        {
            var code = K.Text(text, 12.5, "MutedTextBrush");
            code.FlowDirection = FlowDirection.LeftToRight;
            Put(code, text);
            return code;
        }

        // A SHA-256 is two lines of the same length, and one value to a screen reader.
        private static void Put(TextBlock code, string text)
        {
            code.Text = text.Length == 64 ? text[..32] + "\n" + text[32..] : text;
            AutomationProperties.SetName(code, text);
        }

        private Tap Link(string address)
        {
            var link = K.TextButton(address, () => App.Browse(address));
            link.HorizontalAlignment = HorizontalAlignment.Left;
            link.Padding = default;
            link.MinHeight = 40;
            return link;
        }

        private async Task Sum(string file, TextBlock into)
        {
            try
            {
                Put(into, await Task.Run(() =>
                {
                    using var bytes = File.OpenRead(file);
                    return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
                }));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.Host.Log(ex); Put(into, ex.Message); }
        }
    }
}
