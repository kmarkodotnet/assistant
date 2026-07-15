using FamilyOs.Application.Search.Handlers;

namespace FamilyOs.Application.Tests.Search;

public sealed class QaHandlerTests
{
    [Theory]
    // Short question (< 40 chars) — always condensed regardless of wording.
    [InlineData("És a Fordé?", true)]
    [InlineData("Mikor?", true)]
    // Long, self-contained questions — no follow-up starter, skip condensation.
    [InlineData("Mikor jár le a Kovács család otthonbiztosításának éves díjfizetési határideje?", false)]
    // Long question that DOES open with a follow-up starter — still condensed.
    [InlineData("Az a biztosítás amit tavaly kötöttünk mikor jár le pontosan és mennyit kell érte fizetni?", true)]
    public void ShouldCondense_ReturnsExpected(string query, bool expected)
    {
        var result = QaHandler.ShouldCondense(query);

        Assert.Equal(expected, result);
    }

    [Fact]
    public void ShouldCondense_EmptyQuery_ReturnsTrue()
    {
        // Length 0 < threshold — condensation would run, but QaHandler only calls this when
        // req.Conversation is non-empty, so an empty query never reaches the condenser alone.
        Assert.True(QaHandler.ShouldCondense(string.Empty));
    }
}
