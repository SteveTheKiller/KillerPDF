using System.Globalization;
using System.IO;
using System.Windows;
using KillerPDF.Services;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPDF.Tests;

// Text stamps (#542): a template of text and {tokens} placed from the Sign card. A date with a format, and
// list variables set up once with a default, resolve when the stamp is placed. The stamp is then plain markup.
public sealed class TextStampTests
{
    private static readonly DateTime Now = new(2026, 12, 5, 9, 7, 0);

    private static readonly TextStampVariable Name = new() { Name = "Name", Values = ["Terada", "Yamada"], Default = "Terada" };
    private static readonly TextStampVariable Comment = new() { Name = "Comment", Values = ["OK", "Checked", "Needs fix"], Default = "OK" };

    private static string Resolve(string text, params (string Name, string Value)[] values) =>
        TextStampTokens.Resolve(text, Now, values.ToDictionary(pair => pair.Name, pair => pair.Value, StringComparer.Ordinal));

    [Fact]
    public void ABareDateReadsLikeTheMacroDate() => Assert.Equal("2026-12-05", Resolve("{date}"));

    [Theory]
    [InlineData("de-DE")]
    [InlineData("ja-JP")]
    [InlineData("en-US")]
    public void SlashesAndColonsStayWhatTheTemplateSays(string culture)
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal("2026/12/05 09:07", Resolve("{date:yyyy/MM/dd HH:mm}"));
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void AnEraFormatUsesTheJapaneseCalendar() => Assert.Equal("令和8年12月5日", Resolve("{date:ggy年M月d日}"));

    [Fact]
    public void ListVariablesTakeTheirChosenValues() =>
        Assert.Equal("2026/12/05 Yamada [Checked]",
            Resolve("{date:yyyy/MM/dd} {Name} [{Comment}]", ("Name", "Yamada"), ("Comment", "Checked")));

    [Fact]
    public void AJapaneseVariableNameWorks() => Assert.Equal("寺田 確認", Resolve("{名前} {判定}", ("名前", "寺田"), ("判定", "確認")));

    [Theory]
    [InlineData("{Unknown} stays", "{Unknown} stays")]
    [InlineData("{date:} and {", "{date:} and {")]
    [InlineData("{{literal}}", "{literal}")]
    [InlineData("open {Name", "open {Name")]
    [InlineData("{date:%}", "{date:%}")]
    public void AnythingItCannotReadStaysAsText(string text, string expected) =>
        Assert.Equal(expected, Resolve(text, ("Name", "Terada")));

    [Fact]
    public void ThePickerAsksForEachListVariableOnceInOrder()
    {
        IReadOnlyList<TextStampVariable> used = TextStampTokens.ListVariables("{Comment} {date} {Name} {Comment} {Other}", [Name, Comment]);

        Assert.Equal(["Comment", "Name"], used.Select(variable => variable.Name));
    }

    [Theory]
    [InlineData("Name", true)]
    [InlineData("名前", true)]
    [InlineData("date", false)]
    [InlineData("Page", false)]
    [InlineData("filename", false)]
    [InlineData("", false)]
    [InlineData(" Name", false)]
    [InlineData("a:b", false)]
    [InlineData("a{b", false)]
    public void VariableNamesStayClearOfTheBuiltInTokens(string name, bool valid) =>
        Assert.Equal(valid, TextStampTokens.IsValidVariableName(name));

    [Fact]
    public void TheLibraryRoundTripsAndKeepsADamagedFileAside()
    {
        string folder = Path.Combine(Path.GetTempPath(), "killerpdf-textstamps-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "text-stamps.json");
        try
        {
            var store = new TextStampStore(folder, file);
            store.Load();
            store.Library.Variables.Add(Name);
            store.Library.Templates.Add(new TextStampTemplate { Name = "Received", Text = "{date:yyyy/MM/dd} {Name}", Frame = true });
            Assert.True(store.Persist());

            var reread = new TextStampStore(folder, file);
            reread.Load();
            Assert.Null(reread.PreservedDamagedFile);
            Assert.Equal("{date:yyyy/MM/dd} {Name}", Assert.Single(reread.Library.Templates).Text);
            Assert.Equal(["Terada", "Yamada"], Assert.Single(reread.Library.Variables).Values);

            File.WriteAllText(file, "{ not json");
            var damaged = new TextStampStore(folder, file);
            damaged.Load();
            Assert.NotNull(damaged.PreservedDamagedFile);
            Assert.Empty(damaged.Library.Templates);
            Assert.True(File.Exists(damaged.PreservedDamagedFile));
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    [Fact]
    public void ADuplicateOrReservedVariableMakesTheLibraryDamaged()
    {
        string folder = Path.Combine(Path.GetTempPath(), "killerpdf-textstamps-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "text-stamps.json");
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(file, """{"Variables":[{"Name":"date","Values":["x"],"Default":"x"}],"Templates":[]}""");
            var store = new TextStampStore(folder, file);
            store.Load();
            Assert.NotNull(store.PreservedDamagedFile);
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    [Fact]
    public void APlacedStampWithJapaneseTextSavesItsText()
    {
        string folder = Path.Combine(Path.GetTempPath(), "killerpdf-textstamp-burn-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "stamped.pdf");
        try
        {
            File.WriteAllBytes(path, new PdfDocumentBuilder().AddPage(300, 200, new PdfContentStreamBuilder()).Build());
            var template = new TextStampTemplate { Text = "{date:yyyy/MM/dd} {名前}", Frame = true };
            var stamp = TextStampPlacement.Build(template, Resolve(template.Text, ("名前", "寺田")), 0, new Point(20, 20), 300, 200);
            var annotations = new Dictionary<int, List<PageAnnotation>> { [0] = [.. stamp] };

            // The print and flatten burn draws the stamp into the page, so its glyphs must come from a font that has them.
            PdfEngineBurn.Burn(path, annotations, new Dictionary<int, (int w, int h)> { [0] = (300, 200) }, forRasterization: true);

            string text = new PdfPageContentReader(PdfDocument.Open(File.ReadAllBytes(path))).Read(0).Text;
            Assert.Contains("2026/12/05", text);
            Assert.Contains("寺田", text);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void AFramedStampIsOneGroupThatFitsItsText()
    {
        var template = new TextStampTemplate { Text = "x", FontSize = 14, Frame = true };

        IReadOnlyList<PageAnnotation> stamp = TextStampPlacement.Build(template, "2026/12/05 Terada [OK]", 2, new Point(40, 50), 600, 800);

        var text = Assert.IsType<TextAnnotation>(stamp[1]);
        var frame = Assert.IsType<InkAnnotation>(stamp[0]);
        Assert.Equal("2026/12/05 Terada [OK]", text.Content);
        Assert.Equal(2, text.PageIndex);
        Assert.NotEqual("", text.GroupId);
        Assert.Equal(text.GroupId, frame.GroupId);
        Assert.True(frame.SquareEnds);
        Assert.False(frame.HasFill);
        Assert.Equal(frame.Points[0], frame.Points[^1]);
        // The box is wide enough that the text sits on one line, and the frame goes round the box.
        Assert.True(text.Width > 140, text.Width.ToString(CultureInfo.InvariantCulture));
        Assert.True(frame.Points.Min(point => point.X) < text.Position.X);
        Assert.True(frame.Points.Max(point => point.X) > text.Position.X + text.Width);

        var plain = TextStampPlacement.Build(template with { Frame = false }, "OK", 0, new Point(0, 0), 600, 800);
        Assert.Equal("", Assert.IsType<TextAnnotation>(Assert.Single(plain)).GroupId);
    }

    [Fact]
    public void TheStampSizeIsInPointsOnAnyRender()
    {
        var template = new TextStampTemplate { Text = "x", FontSize = 14, Frame = false };

        // A render at two canvas units per point draws 14 pt at 28 units, so it exports as 14 pt.
        var box = Assert.IsType<TextAnnotation>(Assert.Single(TextStampPlacement.Build(template, "OK", 0, new Point(0, 0), 2000, 2000, pointsPerUnit: 0.5)));

        Assert.Equal(28, box.FontSize);
    }

    [Fact]
    public void AStampNearTheEdgeStaysOnThePage()
    {
        var template = new TextStampTemplate { Text = "x", FontSize = 14, Frame = true };

        IReadOnlyList<PageAnnotation> stamp = TextStampPlacement.Build(template, "2026/12/05 Terada", 0, new Point(590, 790), 600, 800);

        var frame = Assert.IsType<InkAnnotation>(stamp[0]);
        Assert.True(frame.Points.Max(point => point.X) <= 600);
        Assert.True(frame.Points.Max(point => point.Y) <= 800);
    }
}
