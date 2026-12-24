using System.Reflection;
using System.Runtime.CompilerServices;
using KillerPdf.Engine.Filters.Jbig2;
using Xunit;

namespace KillerPdf.Engine.Tests.Filters;

/// <summary>
/// Pages are decoded on several threads. The MMR code tables used to be filled by the first picture, so a second one
/// that started meanwhile could find a table missing and came out white, with no error.
/// </summary>
public sealed class Jbig2SharedStateTests
{
    [Fact]
    public void PicturesDecodedAtOnceShareNothingThatIsFilledLater()
    {
        Type[] types = [.. typeof(Jbig2Document).Assembly.GetTypes()
            .Where(type => type.Namespace == typeof(Jbig2Document).Namespace
                && !type.IsDefined(typeof(CompilerGeneratedAttribute)))];

        string[] filledLater = [.. types
            .SelectMany(type => type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            .Where(field => !field.IsInitOnly && !field.IsLiteral && !field.IsDefined(typeof(ThreadStaticAttribute)))
            .Select(field => field.DeclaringType?.Name + "." + field.Name)
            .Order(StringComparer.Ordinal)];

        Assert.Contains(types, type => type.Name == "MMRDecompressor");
        Assert.Empty(filledLater);
    }
}
