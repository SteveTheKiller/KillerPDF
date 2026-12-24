using System.Collections.Generic;
using System.Globalization;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests
{
    public class DocumentTextModelTests
    {
        private static DocumentTextModel Model(params string[] pages) =>
            new(pages.Length, page => pages[page]);

        [Fact]
        public void ReadsAcrossPagesWithASeparator()
        {
            var model = Model("Hello world", "Second page");

            Assert.Equal("Hello world\nSecond page", model.GetText(model.Start, model.End));
            Assert.Equal(new TextPosition(1, 0), model.Normalize(new TextPosition(0, 12)));
        }

        [Fact]
        public void LoadsOnlyThePagesItReaches()
        {
            var loaded = new HashSet<int>();
            var model = new DocumentTextModel(500, page => { loaded.Add(page); return "Page " + page; });

            var (start, end) = model.Enclosing(model.Start, ReadingUnit.Line);

            Assert.Equal("Page 0\n", model.GetText(start, end));
            Assert.DoesNotContain(250, loaded);
        }

        [Fact]
        public void WordsIncludeTheirTrailingSpaceAndLinesTheirNewline()
        {
            var model = Model("one two\nthree four");

            var word = model.Enclosing(new TextPosition(0, 5), ReadingUnit.Word);
            Assert.Equal("two\n", model.GetText(word.Start, word.End));
            var first = model.Enclosing(new TextPosition(0, 1), ReadingUnit.Word);
            Assert.Equal("one ", model.GetText(first.Start, first.End));
            var line = model.Enclosing(new TextPosition(0, 9), ReadingUnit.Line);
            Assert.Equal("three four", model.GetText(line.Start, line.End));
        }

        [Fact]
        public void MoveByLineCrossesPagesAndStopsAtTheEnd()
        {
            var model = Model("a\nb", "c");
            TextPosition start = model.Start, end = model.Start;
            model.Move(ref start, ref end, ReadingUnit.Line, 0);

            Assert.Equal(3, model.Move(ref start, ref end, ReadingUnit.Line, 5));
            Assert.Equal(model.End, start);
            Assert.Equal(start, end);   // a degenerate range stays degenerate
            Assert.Equal(-3, model.Move(ref start, ref end, ReadingUnit.Line, -9));
            Assert.Equal(model.Start, start);
        }

        [Fact]
        public void MoveByPageAndExpandToPage()
        {
            var model = Model("first", "second", "third");
            TextPosition start = new(0, 2), end = new(0, 3);

            Assert.Equal(1, model.Move(ref start, ref end, ReadingUnit.Page, 1));
            Assert.Equal("second\n", model.GetText(start, end));
        }

        [Fact]
        public void CharacterUnitsKeepSurrogatePairsTogether()
        {
            var model = Model("a😀b");
            TextPosition at = model.Start;

            model.MoveEndpoint(ref at, ReadingUnit.Character, 2);

            Assert.Equal(new TextPosition(0, 3), at);
        }

        [Fact]
        public void FindsTextAcrossAPageBreak()
        {
            var model = Model("total due", "now please");

            var found = model.Find(model.Start, model.End, "DUE\nNOW", backward: false, ignoreCase: true);

            Assert.NotNull(found);
            Assert.Equal(new TextPosition(0, 6), found!.Value.Start);
            Assert.Equal("due\nnow", model.GetText(found.Value.Start, found.Value.End));
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void FindKeepsQueryCharactersInTheSourceMatch(bool backward, bool ignoreCase)
        {
            CultureInfo previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
                var model = Model("ab");

                Assert.Null(model.Find(model.Start, model.End, "a\u00adb", backward, ignoreCase));
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Fact]
        public void TaggedPagesReadInStructureOrderAndKeepUntaggedText()
        {
            // Visually: "Right" (MCID 1) sits left of "Left" (MCID 0); the tag tree says 0 then 1.
            var chars = new List<(string, int, int, int?)>
            {
                ("R", 0, 0, 1), ("i", 0, 0, 1),
                ("L", 1, 0, 0), ("e", 1, 0, 0),
                ("x", 2, 1, null)
            };

            PageReadingText page = PageReadingText.BuildTagged(chars, [0, 1]);

            Assert.Equal("Le\nRi\nx", page.Text);
            Assert.Equal([(2, 4)], page.Segments(0, 2));          // "Le" is carets 2..3 on the page
            Assert.Equal([(0, 4)], page.Segments(0, 5));          // both items cover carets 0..3
        }

        [Fact]
        public void CommentsReadAfterThePageBodyWithoutPageGeometry()
        {
            PageReadingText page = PageReadingText.Build([("H", 0, 0), ("i", 0, 0)])
                .WithAppendix(["Comment by Ada: Check the total"]);

            Assert.Equal("Hi\nComment by Ada: Check the total", page.Text);
            Assert.Equal([(0, 2)], page.Segments(0, page.Text.Length));   // only "Hi" has an outline
            Assert.Empty(page.Segments(3, page.Text.Length));
            Assert.Equal("Comment: x", PageReadingText.Empty.WithAppendix(["Comment: x"]).Text);
        }

        [Fact]
        public void EveryLineOnThePageHasItsWordsAndTheCharactersItCovers()
        {
            PageReadingText page = PageReadingText.BuildTagged(
                    [("R", 0, 0, 1), ("i", 0, 0, 1), ("L", 1, 0, 0), ("e", 1, 0, 0), ("x", 2, 1, null), ("y", 3, 1, null)], [0, 1])
                .WithAppendix(["Comment by Ada: Check the total"]);   // has no place on the page

            Assert.Equal([("Le", 2, 4), ("Ri", 0, 2), ("x y", 4, 6)], page.Lines());
            Assert.Empty(PageReadingText.Empty.Lines());
        }

        // A book's text has one line break a paragraph, however many lines the page makes of it.
        [Fact]
        public void AParagraphOfABookIsCutWhereThePageWrapsIt()
        {
            var runs = new PageTextRuns { PdfWidth = 200, PdfHeight = 200, NativeSourceText = "One2 two three\nfour" };
            // The paragraph starts with a large letter two lines tall, and has a small raised one.
            foreach (var (text, at, bottom, top) in new[] { ("O", 0, 82, 112), ("ne", 1, 100, 112), ("2", 3, 105, 112), ("two", 5, 100, 112), ("three", 9, 82, 94), ("four", 15, 60, 72) })
            {
                if (runs.NativeSourceText[Math.Max(0, at - 1)] is ' ' or '\n')
                    runs.Chars.Add(new RunChar(runs.NativeSourceText[(at - 1)..at], double.NaN, double.NaN, 0, 0, sourceStart: at - 1, sourceLength: 1));
                runs.Chars.Add(new RunChar(text, 10, 30, 0, 0, bottom: bottom, top: top, sourceStart: at, sourceLength: text.Length));
            }

            Assert.Equal([("One2 two", 0, 5), ("three", 6, 7), ("four", 8, 9)], PageReadingText.Build(runs).Lines());
        }

        [Fact]
        public void EmptyDocumentIsOneEmptyRange()
        {
            var model = Model();
            Assert.Equal(model.Start, model.End);
            Assert.Equal(string.Empty, model.GetText(model.Start, model.End));
        }
    }
}
