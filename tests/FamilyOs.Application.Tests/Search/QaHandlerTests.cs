using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Search.Handlers;

namespace FamilyOs.Application.Tests.Search;

public sealed class QaHandlerTests
{
    // 07-llm-melyebb-integracio A2 — ResolveStreamDone (guard + fallback detection for streaming)

    [Fact]
    public void ResolveStreamDone_ParseFailed_ReturnsFallbackWithoutRunningGuard()
    {
        var done = new AnswerStreamDone(
            new AnswerResult("Nincs erre vonatkozó adat a rendelkezésre álló dokumentumokban.", [], 0.0),
            ParseFailed: true);

        var result = QaHandler.ResolveStreamDone(done, retrievedChunkIds: ["chunk-1"]);

        Assert.True(result.Fallback);
        Assert.Empty(result.CitedSourceIds);
    }

    [Fact]
    public void ResolveStreamDone_ValidCitations_PassesThroughUnchanged()
    {
        var done = new AnswerStreamDone(
            new AnswerResult("Augusztus 5-én jár le.", ["chunk-1"], 0.9),
            ParseFailed: false);

        var result = QaHandler.ResolveStreamDone(done, retrievedChunkIds: ["chunk-1", "chunk-2"]);

        Assert.False(result.Fallback);
        Assert.Equal("Augusztus 5-én jár le.", result.Answer);
        Assert.Equal(0.9, result.Confidence);
    }

    [Fact]
    public void ResolveStreamDone_CitesChunkNotInRetrievedSet_GuardRejectsAsFallback()
    {
        var done = new AnswerStreamDone(
            new AnswerResult("Augusztus 5-én jár le.", ["chunk-not-retrieved"], 0.9),
            ParseFailed: false);

        var result = QaHandler.ResolveStreamDone(done, retrievedChunkIds: ["chunk-1"]);

        Assert.True(result.Fallback);
        Assert.Empty(result.CitedSourceIds);
        Assert.Equal(0.0, result.Confidence);
    }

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
