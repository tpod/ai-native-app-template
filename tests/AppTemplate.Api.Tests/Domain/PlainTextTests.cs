using AppTemplate.Domain.Common;
using Shouldly;

namespace AppTemplate.Api.Tests.Domain;

public sealed class PlainTextTests
{
    [Fact]
    public void Check_SpacesAround_AreTrimmedBeforeTheLengthCounts()
        => PlainText.Check("  abc ", "sample", "Sample", maxLength: 3).AsT0.ShouldBe("abc");

    [Theory]
    [InlineData(null, "sample.empty")]
    [InlineData("   ", "sample.empty")]
    [InlineData("abcd", "sample.too_long")]
    [InlineData("a\0b", "sample.invalid_character")]
    public void Check_BadText_ReturnsItsCode(string? raw, string code)
        => PlainText.Check(raw, "sample", "Sample", maxLength: 3).AsT1.Code.ShouldBe(code);
}
