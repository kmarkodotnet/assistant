using FamilyOs.Infrastructure.Ai.Options;
using FluentAssertions;

namespace FamilyOs.Infrastructure.Tests.Ai;

public sealed class OllamaInferenceOptionsTests
{
    [Theory]
    [InlineData("extract-deadlines.v1.txt", "extract-deadlines")]
    [InlineData("extract-financial.v2.txt", "extract-financial")]
    [InlineData("sysprefix.v1.txt", "sysprefix")]
    [InlineData("qa-magyar.v1.txt", "qa-magyar")]
    public void NormalizePromptId_StripsVersionAndExtension(string promptId, string expected)
        => OllamaInferenceOptions.NormalizePromptId(promptId).Should().Be(expected);

    [Fact]
    public void NormalizePromptId_NoVersionSegment_StripsOnlyExtension()
        => OllamaInferenceOptions.NormalizePromptId("classify.txt").Should().Be("classify");
}
