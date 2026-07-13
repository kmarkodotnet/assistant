using FamilyOs.Infrastructure.Ai;
using FluentAssertions;

namespace FamilyOs.Infrastructure.Tests.Ai;

public sealed class AiTextWindowTests
{
    [Fact]
    public void HeadTail_ShortText_ReturnsUnchanged()
    {
        var text = "Rövid dokumentum szövege.";

        AiTextWindow.HeadTail(text, headChars: 8000, tailChars: 4000, separator: "\n[…]\n")
            .Should().Be(text);
    }

    [Fact]
    public void HeadTail_ExactlyAtBoundary_ReturnsUnchanged()
    {
        var text = new string('a', 12000);

        AiTextWindow.HeadTail(text, headChars: 8000, tailChars: 4000, separator: "\n[…]\n")
            .Should().Be(text);
    }

    [Fact]
    public void HeadTail_LongText_ReturnsHeadPlusSeparatorPlusTail()
    {
        var head = new string('a', 8000);
        var middle = new string('b', 5000);
        var tail = new string('c', 4000);
        var text = head + middle + tail;

        var result = AiTextWindow.HeadTail(text, headChars: 8000, tailChars: 4000, separator: "\n[…]\n");

        result.Should().StartWith(head);
        result.Should().EndWith(tail);
        result.Should().Contain("\n[…]\n");
        result.Should().NotContain(middle);
    }
}
