using System.Net;
using System.Text;
using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Infrastructure.Ai.Options;
using FamilyOs.Infrastructure.Ai.Providers;
using FamilyOs.Infrastructure.Ai.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FamilyOs.Infrastructure.Tests.Ai;

/// <summary>07-llm-melyebb-integracio A2 — end-to-end (fake HTTP, real streaming/parsing logic)
/// coverage for the streamed Q&amp;A path.</summary>
public sealed class OllamaQuestionAnswererStreamingTests
{
    private sealed class FixedNdjsonHandler(string[] lines) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(string.Join('\n', lines) + '\n', Encoding.UTF8, "application/x-ndjson"),
            };
            return Task.FromResult(response);
        }
    }

    private static string Line(string content, bool done = false) =>
        JsonSerializer.Serialize(new { message = new { role = "assistant", content }, done });

    private static OllamaQuestionAnswererStreaming CreateSut(string[] lines)
    {
        var handler = new FixedNdjsonHandler(lines);
        var httpClient = new HttpClient(handler);
        var options = Options.Create(new OllamaOptions { BaseUrl = "http://ollama:11434", TimeoutSeconds = 10 });
        var client = new OllamaHttpClient(httpClient, options, new OllamaConcurrencyGate(options));
        return new OllamaQuestionAnswererStreaming(
            client, options, Options.Create(new AiQaOptions()), NullLogger<OllamaQuestionAnswererStreaming>.Instance);
    }

    [Fact]
    public async Task StreamAnswerAsync_WellFormedResponse_YieldsDeltasThenDoneWithParsedResult()
    {
        var lines = new[]
        {
            Line("{\"answer\": \""),
            Line("Augusztus 5-én jár le."),
            Line("\", \"citedSourceIds\": [\"chunk-1\"], \"confidence\": 0.9}", done: true),
        };
        var sut = CreateSut(lines);

        var events = new List<AnswerStreamEvent>();
        await foreach (var evt in sut.StreamAnswerAsync("Mikor jár le?", [("chunk-1", "tartalom")]))
            events.Add(evt);

        events.OfType<AnswerTextDelta>().Select(d => d.Text)
            .Aggregate("", (acc, t) => acc + t).Should().Be("Augusztus 5-én jár le.");

        var done = events.OfType<AnswerStreamDone>().Single();
        done.ParseFailed.Should().BeFalse();
        done.Result.Answer.Should().Be("Augusztus 5-én jár le.");
        done.Result.CitedSourceIds.Should().BeEquivalentTo(["chunk-1"]);
        done.Result.Confidence.Should().Be(0.9);
    }

    [Fact]
    public async Task StreamAnswerAsync_MalformedFinalJson_YieldsDoneWithParseFailedFallback()
    {
        var lines = new[]
        {
            Line("{\"answer\": \"Reszleges"),
            Line("", done: true), // stream ends mid-string — never-closed JSON
        };
        var sut = CreateSut(lines);

        var events = new List<AnswerStreamEvent>();
        await foreach (var evt in sut.StreamAnswerAsync("Kérdés?", [("chunk-1", "tartalom")]))
            events.Add(evt);

        var done = events.OfType<AnswerStreamDone>().Single();
        done.ParseFailed.Should().BeTrue();
        done.Result.CitedSourceIds.Should().BeEmpty();
        done.Result.Answer.Should().Be("Nincs erre vonatkozó adat a rendelkezésre álló dokumentumokban.");
    }
}
