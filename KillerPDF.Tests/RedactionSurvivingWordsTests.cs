using System.Text;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>2.0.1: the check for redacted words left in a finished file fails closed: when it cannot read the file it names
/// every word, so the warning still shows.</summary>
public sealed class RedactionSurvivingWordsTests
{
    [Theory]
    [InlineData("not a pdf at all")]
    [InlineData("%PDF-1.7\n1 0 obj\n<< /Length 999999 >>\nstream\n\u0001\u0002")]
    public void AFileTheCheckCannotReadNamesEveryWord(string content)
    {
        string said = PdfEngineIntegration.SurvivingWords(Encoding.Latin1.GetBytes(content), ["alpha", "beta"]);

        Assert.Contains("alpha", said);
        Assert.Contains("beta", said);
    }
}
