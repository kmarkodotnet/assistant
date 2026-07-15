using FamilyOs.Infrastructure.Ai.Tasks;
using FluentAssertions;

namespace FamilyOs.Infrastructure.Tests.Ai;

/// <summary>07-llm-melyebb-integracio A2 — the "answer" field is streamed out of a growing raw
/// JSON buffer token-by-token; these tests cover the state machine independent of any HTTP call,
/// including escape sequences split across two Feed() calls (the realistic case, since Ollama's
/// own token boundaries rarely line up with JSON escape boundaries).</summary>
public sealed class AnswerFieldStreamExtractorTests
{
    [Fact]
    public void Feed_SingleCall_ExtractsFullAnswerText()
    {
        var sut = new AnswerFieldStreamExtractor();

        var result = sut.Feed("{\"answer\": \"Augusztus 5-én jár le.\", \"citedSourceIds\": []}");

        result.Should().Be("Augusztus 5-én jár le.");
    }

    [Fact]
    public void Feed_MultipleDeltas_AccumulatesAnswerAcrossCalls()
    {
        var sut = new AnswerFieldStreamExtractor();

        var r1 = sut.Feed("{\"answ");
        var r2 = sut.Feed("er\": \"Augusztus");
        var r3 = sut.Feed(" 5-én jár le.\", \"citedSourceIds");
        var r4 = sut.Feed("\": []}");

        (r1 + r2 + r3 + r4).Should().Be("Augusztus 5-én jár le.");
    }

    [Fact]
    public void Feed_StopsEmittingAfterClosingQuote_IgnoresRestOfDocument()
    {
        var sut = new AnswerFieldStreamExtractor();

        var result = sut.Feed("{\"answer\": \"Rövid válasz.\", \"citedSourceIds\": [\"chunk-1\"], \"confidence\": 0.9}");

        result.Should().Be("Rövid válasz.");
        result.Should().NotContain("chunk-1");
        result.Should().NotContain("confidence");
    }

    [Fact]
    public void Feed_EscapedQuoteInsideAnswer_DoesNotEndTheStringEarly()
    {
        var sut = new AnswerFieldStreamExtractor();

        var result = sut.Feed("{\"answer\": \"A dokumentum \\\"Fontos\\\" cimu, 2026-08-01-en jar le.\"}");

        result.Should().Be("A dokumentum \"Fontos\" cimu, 2026-08-01-en jar le.");
    }

    [Fact]
    public void Feed_EscapeSequenceSplitAcrossTwoDeltas_StillUnescapesCorrectly()
    {
        var sut = new AnswerFieldStreamExtractor();

        // The backslash arrives in one delta, the escaped character in the next — a realistic
        // split given Ollama streams by model token, not by JSON syntax boundary.
        var r1 = sut.Feed("{\"answer\": \"Idezet: \\");
        var r2 = sut.Feed("\"vege\\\".\"}");

        (r1 + r2).Should().Be("Idezet: \"vege\".");
    }

    [Fact]
    public void Feed_KeyPatternSplitAcrossDeltas_StillDetectsTheAnswerField()
    {
        var sut = new AnswerFieldStreamExtractor();

        var r1 = sut.Feed("{\"ans");
        var r2 = sut.Feed("wer\":");
        var r3 = sut.Feed(" \"Ok.\"}");

        (r1 + r2 + r3).Should().Be("Ok.");
    }

    [Fact]
    public void Feed_NewlineAndTabEscapes_AreDecoded()
    {
        var sut = new AnswerFieldStreamExtractor();

        var result = sut.Feed("{\"answer\": \"Elso sor.\\nMasodik\\tsor.\"}");

        result.Should().Be("Elso sor.\nMasodik\tsor.");
    }

    [Fact]
    public void Feed_NoAnswerKeyYet_ReturnsEmptyWithoutThrowing()
    {
        var sut = new AnswerFieldStreamExtractor();

        var result = sut.Feed("{\"citedSourceIds\": [");

        result.Should().BeEmpty();
    }
}
