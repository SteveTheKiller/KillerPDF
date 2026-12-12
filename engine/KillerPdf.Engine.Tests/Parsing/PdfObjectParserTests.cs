using System.Text;
using KillerPdf.Engine.Objects;
using KillerPdf.Engine.Parsing;
using KillerPdf.Engine.Syntax;
using Xunit;

namespace KillerPdf.Engine.Tests.Parsing;

public sealed class PdfObjectParserTests
{
    [Fact]
    public void ParseObject_BuildsNestedArraysAndDictionaries()
    {
        PdfObject result = Parser("<< /Type /Example /Count 2 /Enabled true /Items [(one) <74776f> null] >>")
            .ParseObject();

        var dictionary = Assert.IsType<PdfDictionary>(result);
        Assert.Equal("Example", Assert.IsType<PdfName>(dictionary[Name("Type")]).ValueAsLatin1());
        Assert.Equal(2, Assert.IsType<PdfInteger>(dictionary[Name("Count")]).Value);
        Assert.True(Assert.IsType<PdfBoolean>(dictionary[Name("Enabled")]).Value);

        var items = Assert.IsType<PdfArray>(dictionary[Name("Items")]);
        Assert.Equal(3, items.Count);
        Assert.Equal("one", Text(Assert.IsType<PdfString>(items[0])));
        Assert.Equal(PdfStringForm.Literal, Assert.IsType<PdfString>(items[0]).Form);
        Assert.Equal("two", Text(Assert.IsType<PdfString>(items[1])));
        Assert.Equal(PdfStringForm.Hexadecimal, Assert.IsType<PdfString>(items[1]).Form);
        Assert.Same(PdfNull.Instance, items[2]);
    }

    // ISO 32000-2, 7.3.7: a dictionary entry whose value is null is the same as no entry at all.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ParseObject_LeavesOutAnOptionalCatalogOrPageEntryWhoseValueIsNull(bool recovery)
    {
        var dictionary = Assert.IsType<PdfDictionary>(new PdfObjectParser(Encoding.ASCII.GetBytes(
            "<< /Annots null%comment\r\n /Kept 2 /Inner << /Names null /ProcSet null /Font null /XObject null >> "
            + "/Items [null 1] /Structure null >>"),
            allowDuplicateDictionaryKeys: recovery).ParseObject());

        // The data saved with editable page text names a null /Structure, and a hash covers it.
        Assert.Equal(["Inner", "Items", "Kept", "Structure"],
            dictionary.Keys.Select(key => key.ValueAsLatin1()).Order(StringComparer.Ordinal));
        Assert.Empty(Assert.IsType<PdfDictionary>(dictionary[Name("Inner")]));
        // An array holds its place, so a null in one stays.
        Assert.Equal(2, Assert.IsType<PdfArray>(dictionary[Name("Items")]).Count);
    }

    [Fact]
    public void ParseObject_RecognizesIndirectReferenceWithoutConsumingFollowingObject()
    {
        var parser = Parser("12 4 R /Next");

        var reference = Assert.IsType<PdfIndirectReference>(parser.ParseObject());
        Assert.Equal(12, reference.ObjectNumber);
        Assert.Equal(4, reference.Generation);
        Assert.Equal("Next", Assert.IsType<PdfName>(parser.ParseObject()).ValueAsLatin1());
    }

    [Fact]
    public void ParseObject_DoesNotMistakeAdjacentIntegersForAReference()
    {
        var parser = Parser("12 4 value");

        Assert.Equal(12, Assert.IsType<PdfInteger>(parser.ParseObject()).Value);
        Assert.Equal(4, Assert.IsType<PdfInteger>(parser.ParseObject()).Value);
    }

    [Fact]
    public void ParseSingleObject_AllowsTriviaButRejectsAnotherObject()
    {
        Assert.Equal(12, Assert.IsType<PdfInteger>(Parser("12 % done\n").ParseSingleObject()).Value);
        Assert.Throws<PdfSyntaxException>(() => Parser("12 13").ParseSingleObject());
    }

    [Theory]
    [InlineData("34.", 34.0)]
    [InlineData("-.125", -0.125)]
    public void ParseObject_ParsesRealNumbersInvariantly(string source, double expected)
    {
        Assert.Equal(expected, Assert.IsType<PdfReal>(Parser(source).ParseObject()).Value);
    }

    [Fact]
    public void ParseIndirectObject_ParsesHeaderValueAndTerminator()
    {
        PdfIndirectObject result = Parser("27 3 obj << /Length 5 >> endobj").ParseIndirectObject();

        Assert.Equal(27, result.ObjectNumber);
        Assert.Equal(3, result.Generation);
        Assert.Equal(0, result.Offset);
        Assert.Equal(5, Assert.IsType<PdfInteger>(Assert.IsType<PdfDictionary>(result.Value)[Name("Length")]).Value);
    }

    [Theory]
    [InlineData("-1 0 R")]
    [InlineData("1 65536 R")]
    [InlineData("2147483648 0 R")]
    public void ParseObject_RejectsOutOfRangeReferences(string source)
    {
        Assert.Throws<PdfSyntaxException>(() => Parser(source).ParseObject());
    }

    [Theory]
    [InlineData("<< /A 1 /A 2 >>")]
    [InlineData("<< 1 /A >>")]
    [InlineData("[1 2")]
    [InlineData("12 0 obj true")]
    [InlineData("keyword")]
    public void ParseObject_RejectsMalformedObjectSyntax(string source)
    {
        var parser = Parser(source);
        Assert.Throws<PdfSyntaxException>(() =>
        {
            if (source.Contains(" obj ", StringComparison.Ordinal))
                parser.ParseIndirectObject();
            else
                parser.ParseObject();
        });
    }

    [Fact]
    public void ParseObject_CompatibilityRecoveryUsesLastDuplicateDictionaryValue()
    {
        var parser = new PdfObjectParser(
            Encoding.ASCII.GetBytes("<< /PageMode /UseNone /PageMode /UseOutlines >>"),
            allowDuplicateDictionaryKeys: true);

        PdfDictionary dictionary = Assert.IsType<PdfDictionary>(parser.ParseObject());

        Assert.Equal("UseOutlines",
            Assert.IsType<PdfName>(dictionary[Name("PageMode")]).ValueAsLatin1());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(40)]
    public void ParsedDictionariesOfAnySizeKeepTheirOrderAndFindEveryKey(int count)
    {
        string body = string.Concat(Enumerable.Range(0, count).Select(index => $"/K{index} {index} "));
        var dictionary = Assert.IsType<PdfDictionary>(
            new PdfObjectParser(Encoding.ASCII.GetBytes($"<< {body}>>")).ParseObject());

        Assert.Equal(count, dictionary.Count);
        Assert.Equal(Enumerable.Range(0, count).Select(index => $"K{index}"),
            dictionary.Keys.Select(key => key.ValueAsLatin1()));
        Assert.Equal(Enumerable.Range(0, count).Select(index => (long)index),
            dictionary.Values.Select(value => Assert.IsType<PdfInteger>(value).Value));
        for (int index = 0; index < count; index++)
        {
            Assert.True(dictionary.TryGetValue(Name($"K{index}"), out PdfObject found));
            Assert.Equal(index, Assert.IsType<PdfInteger>(found).Value);
            Assert.True(dictionary.ContainsKey(Name($"K{index}")));
        }
        Assert.False(dictionary.TryGetValue(Name("Missing"), out _));
        Assert.False(dictionary.ContainsKey(Name($"K{count}")));
        Assert.Throws<KeyNotFoundException>(() => dictionary[Name("Missing")]);

        var duplicated = $"<< {body}/K0 /Last >>";
        Assert.Throws<PdfSyntaxException>(() =>
            new PdfObjectParser(Encoding.ASCII.GetBytes(duplicated)).ParseObject());
        var recovered = Assert.IsType<PdfDictionary>(new PdfObjectParser(
            Encoding.ASCII.GetBytes(duplicated), allowDuplicateDictionaryKeys: true).ParseObject());
        // A repeated key keeps its first place and takes its last value.
        Assert.Equal(count, recovered.Count);
        Assert.Equal("K0", recovered.First().Key.ValueAsLatin1());
        Assert.Equal("Last", Assert.IsType<PdfName>(recovered[Name("K0")]).ValueAsLatin1());
    }

    [Theory]
    [InlineData("Type")]
    [InlineData("MediaBox")]
    [InlineData("P")]
    [InlineData("MyOwnName")]
    [InlineData("Typ")]
    [InlineData("TypeX")]
    public void ParsedNamesMatchNamesBuiltFromTheSameBytes(string text)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(text);
        var parsed = Assert.IsType<PdfDictionary>(
            new PdfObjectParser(Encoding.ASCII.GetBytes($"<< /{text} /{text} >>")).ParseObject());
        var built = new PdfName(bytes);

        (PdfName key, PdfObject value) = Assert.Single(parsed);
        Assert.Equal(built, key);
        Assert.Equal(built, value);
        Assert.Equal(built.GetHashCode(), key.GetHashCode());
        Assert.Equal(text, key.ValueAsLatin1());
        Assert.True(parsed.ContainsKey(built));
    }

    [Fact]
    public void BuiltDictionariesRejectDuplicateKeysAtAnySize()
    {
        foreach (int count in new[] { 2, 12 })
        {
            var entries = Enumerable.Range(0, count)
                .Select(index => new KeyValuePair<PdfName, PdfObject>(Name($"K{index}"), new PdfInteger(index)))
                .Append(new KeyValuePair<PdfName, PdfObject>(Name("K1"), new PdfInteger(99)));
            Assert.Throws<ArgumentException>(() => new PdfDictionary(entries));
            var built = new PdfDictionary(entries.SkipLast(1));
            Assert.Equal(1, Assert.IsType<PdfInteger>(built[Name("K1")]).Value);
            Assert.Equal(count, built.Count());
        }
    }

    [Theory]
    [InlineData("1 0 obj\n<< /Length 5 >>\nhello\nendstream\nendobj", "hello")]
    [InlineData("1 0 obj\n<< /Length 999 >>\nstream\nhello\nendstream\nendobj", "hello")]
    [InlineData("1 0 obj\n<< /Length /Bad >>\nstream\nhello\nendstream\nendobj", "hello")]
    [InlineData("1 0 obj\n<< /Filter /Nope >>\nstream\nhello\nendstream\nendobj", "hello")]
    [InlineData("1 0 obj\n<< /Length 5 >>\nstream\nhello\nendobj", "hello")]
    [InlineData("1 0 obj\n<< /Length 5 >>\nstream\nhello\nendstream\n junk here\nendobj", "hello")]
    [InlineData("1 0 obj\n<< /Length 1 >>\nstream\nA1x\nendstream\nendobj", "A1x")]
    [InlineData("1 0 obj\n<< /Length 1 >>\nstream\nA)\nendstream\nendobj", "A)")]
    [InlineData("1 0 obj\n<< /Length 1 >>\nstream\nA<GG>\nendstream\nendobj", "A<GG>")]
    public void ParseIndirectObject_CompatibilityRecoveryRepairsMalformedStreams(
        string source, string expected)
    {
        var strict = new PdfObjectParser(Encoding.ASCII.GetBytes(source));
        var lenient = new PdfObjectParser(Encoding.ASCII.GetBytes(source),
            allowDuplicateDictionaryKeys: true);

        Assert.ThrowsAny<FormatException>(() => strict.ParseIndirectObject());
        PdfStream stream = Assert.IsType<PdfStream>(lenient.ParseIndirectObject().Value);

        Assert.Equal(expected, Encoding.ASCII.GetString(stream.EncodedData.Span));
    }

    // #531: a scanner app wrote an image's decoded size as its Length, far past the end of
    // the file, and the payload ran over the old 1 MB search window for endstream.
    [Fact]
    public void ParseIndirectObject_CompatibilityRecoveryFindsEndstreamPastALengthLongerThanTheFile()
    {
        byte[] payload = new byte[3 * 1024 * 1024];
        new Random(531).NextBytes(payload);
        for (int index = 0; index < payload.Length; index++)
            if (payload[index] == (byte)'e') payload[index] = (byte)'f';
        byte[] source = [
            .. Encoding.ASCII.GetBytes("1 0 obj\n<< /Length 15044784 >>\nstream\n"),
            .. payload,
            .. Encoding.ASCII.GetBytes("\nendstream\nendobj")];
        var lenient = new PdfObjectParser(source, allowDuplicateDictionaryKeys: true);

        PdfStream stream = Assert.IsType<PdfStream>(lenient.ParseIndirectObject().Value);

        Assert.True(stream.EncodedData.Span.SequenceEqual(payload));
    }

    // Without a usable Length the search for endstream may run to the end of the file, but it stops at the first
    // delimited one: every later endstream is farther from where the payload starts. A damaged file with many such
    // streams read each one's search through the rest of the file, which cost streams times file size.
    [Fact]
    public void ParseIndirectObject_CompatibilityRecoveryStopsAtTheFirstEndstreamWithoutALength()
    {
        const int Streams = 12000;
        byte[] payload = new byte[4096];
        Array.Fill(payload, (byte)'x');
        var file = new List<byte>();
        for (int index = 1; index <= Streams; index++)
        {
            file.AddRange(Encoding.ASCII.GetBytes($"{index} 0 obj\n<< /Length /Bad >>\nstream\n"));
            file.AddRange(payload);
            file.AddRange(Encoding.ASCII.GetBytes("\nendstream\nendobj\n"));
        }
        var lenient = new PdfObjectParser(file.ToArray(), allowDuplicateDictionaryKeys: true);

        var timer = System.Diagnostics.Stopwatch.StartNew();
        for (int index = 1; index <= Streams; index++)
        {
            PdfStream stream = Assert.IsType<PdfStream>(lenient.ParseIndirectObject().Value);
            Assert.Equal(payload.Length, stream.EncodedData.Length);
        }
        timer.Stop();

        // About 50 MB read once takes milliseconds; reading the rest of the file for each stream takes many seconds.
        Assert.True(timer.Elapsed < TimeSpan.FromSeconds(3), $"Recovering {Streams} streams took {timer.Elapsed}.");
    }

    [Fact]
    public void ParseObject_CompatibilityRecoverySkipsNonNameDictionaryKeys()
    {
        var parser = new PdfObjectParser(
            Encoding.ASCII.GetBytes("<< /A 1 0 R 7 /B 2 >>"), allowDuplicateDictionaryKeys: true);

        PdfDictionary dictionary = Assert.IsType<PdfDictionary>(parser.ParseObject());

        Assert.Equal(2, dictionary.Count);
        Assert.Equal(2, Assert.IsType<PdfInteger>(dictionary[Name("B")]).Value);
    }

    [Fact]
    public void ParseIndirectObject_CompatibilityRecoveryReadsDictionaryWithDamagedOpening()
    {
        // PDFBOX-4352-0 stores its encryption dictionary as "E< /CF ... >>".
        const string source = "6 0 obj\nE< /A 1 /B (x) >>\nendobj";
        var parser = new PdfObjectParser(Encoding.Latin1.GetBytes(source), allowDuplicateDictionaryKeys: true);

        PdfDictionary dictionary = Assert.IsType<PdfDictionary>(parser.ParseIndirectObject().Value);

        Assert.Equal(1, Assert.IsType<PdfInteger>(dictionary[Name("A")]).Value);
        Assert.Equal("x", Text(Assert.IsType<PdfString>(dictionary[Name("B")])));
        Assert.Throws<PdfSyntaxException>(() => Parser(source).ParseIndirectObject());
    }

    [Fact]
    public void ParseObject_EnforcesNestingLimit()
    {
        string source = new string('[', PdfObjectParser.MaximumNestingDepth + 1)
                      + new string(']', PdfObjectParser.MaximumNestingDepth + 1);

        PdfSyntaxException error = Assert.Throws<PdfSyntaxException>(() => Parser(source).ParseObject());
        Assert.Contains("nesting limit", error.Message, StringComparison.Ordinal);
    }

    private static PdfObjectParser Parser(string source) =>
        new(Encoding.Latin1.GetBytes(source));

    private static PdfName Name(string value) => new(Encoding.Latin1.GetBytes(value));
    private static string Text(PdfString value) => Encoding.Latin1.GetString(value.Bytes.Span);
}
