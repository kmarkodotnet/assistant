using System.Net;
using System.Text;
using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Ai;
using FamilyOs.Application.Common.Abstractions;
using FamilyOs.Domain.Enums;
using FamilyOs.Infrastructure.Ai.Options;
using FamilyOs.Infrastructure.Ai.Providers;
using FamilyOs.Infrastructure.Ai.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace FamilyOs.Infrastructure.Tests.Ai;

/// <summary>
/// 07-llm-melyebb-integracio C1 — the read-only agent loop's round-limit, tool-dispatch/audit,
/// and error-tolerance behavior. Uses a real <see cref="OllamaHttpClient"/> against a fake
/// <see cref="HttpMessageHandler"/> (established pattern, see <c>OllamaHttpClientTests</c>) so
/// the wire format is exercised for real, not just the loop logic.
/// </summary>
public sealed class OllamaReadOnlyAgentTests
{
    private static readonly ToolExecutionContext Ctx =
        new(Guid.NewGuid(), null, "Adult", DateTime.UtcNow, "Europe/Budapest");

    private sealed class SequencedChatHandler(params string[] responses) : HttpMessageHandler
    {
        private int _index;
        public int CallCount { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            CallCount++;
            if (request.Content is not null)
                await request.Content.ReadAsStringAsync(ct); // drain, not asserted on here

            var body = responses[Math.Min(_index, responses.Length - 1)];
            _index++;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
        }
    }

    private static string ToolCallResponse(string toolName, object args) => JsonSerializer.Serialize(new
    {
        message = new
        {
            role = "assistant",
            content = "",
            tool_calls = new[] { new { function = new { name = toolName, arguments = args } } },
        },
    });

    private static string FinalAnswerResponse(string content) => JsonSerializer.Serialize(new
    {
        message = new { role = "assistant", content },
    });

    private static IReadOnlyTool FakeTool(string name, ReadOnlyToolResult result)
    {
        var tool = Substitute.For<IReadOnlyTool>();
        tool.Name.Returns(name);
        tool.Description.Returns("teszt tool");
        tool.JsonSchema.Returns(JsonDocument.Parse("{}").RootElement);
        tool.ExecuteAsync(Arg.Any<JsonElement>(), Arg.Any<ToolExecutionContext>(), Arg.Any<CancellationToken>())
            .Returns(result);
        return tool;
    }

    private static OllamaReadOnlyAgent BuildAgent(
        HttpMessageHandler handler, IReadOnlyToolRegistry registry, out IAuditLogger auditLogger, int maxRounds = 5)
    {
        var httpClient = new HttpClient(handler);
        var ollamaOptions = Options.Create(new OllamaOptions { BaseUrl = "http://ollama:11434", TimeoutSeconds = 10 });
        var client = new OllamaHttpClient(httpClient, ollamaOptions, new OllamaConcurrencyGate(ollamaOptions));
        var agentOptions = Options.Create(new AiAgentOptions { Enabled = true, MaxToolRounds = maxRounds });
        auditLogger = Substitute.For<IAuditLogger>();
        return new OllamaReadOnlyAgent(client, registry, ollamaOptions, agentOptions, auditLogger, NullLogger<OllamaReadOnlyAgent>.Instance);
    }

    [Fact]
    public async Task AnswerAsync_NoToolCallNeeded_ReturnsFinalAnswerImmediately()
    {
        var handler = new SequencedChatHandler(FinalAnswerResponse("Nincs szükség tool-hívásra, a válasz: 42."));
        var registry = new ReadOnlyToolRegistry([]);
        var agent = BuildAgent(handler, registry, out var auditLogger);

        var result = await agent.AnswerAsync("kérdés", Ctx, default);

        result.Answer.Should().Be("Nincs szükség tool-hívásra, a válasz: 42.");
        result.ToolRoundsUsed.Should().Be(1);
        result.CitedSourceIds.Should().BeEmpty();
        handler.CallCount.Should().Be(1);
        await auditLogger.DidNotReceiveWithAnyArgs().LogAsync(default, default, default, default, default, default, default, default);
    }

    [Fact]
    public async Task AnswerAsync_OneToolCallThenFinalAnswer_ExecutesToolAndCitesSources()
    {
        var handler = new SequencedChatHandler(
            ToolCallResponse("search_documents", new { query = "biztosítás" }),
            FinalAnswerResponse("A biztosítás 2027-03-01-ig érvényes."));
        var tool = FakeTool("search_documents", new ReadOnlyToolResult(true, """{"results":[]}""", ["doc-1"]));
        var registry = new ReadOnlyToolRegistry([tool]);
        var agent = BuildAgent(handler, registry, out var auditLogger);

        var result = await agent.AnswerAsync("mikor jár le a biztosítás", Ctx, default);

        result.Answer.Should().Be("A biztosítás 2027-03-01-ig érvényes.");
        result.CitedSourceIds.Should().Contain("doc-1");
        result.ToolRoundsUsed.Should().Be(2);
        result.Confidence.Should().BeGreaterThan(0.3); // sources were cited
        await tool.Received(1).ExecuteAsync(Arg.Any<JsonElement>(), Ctx, Arg.Any<CancellationToken>());
        await auditLogger.Received(1).LogAsync(
            AuditAction.AiCall, Ctx.UserAccountId, "ReadOnlyTool:search_documents",
            Arg.Any<Guid?>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnswerAsync_ModelNeverStopsCallingTools_StopsAtMaxRoundsWithoutExceedingIt()
    {
        var tool = FakeTool("search_documents", new ReadOnlyToolResult(true, """{"results":[]}""", []));
        // Always returns a tool_call — the model "never" gives a final answer.
        var handler = new SequencedChatHandler(ToolCallResponse("search_documents", new { query = "x" }));
        var registry = new ReadOnlyToolRegistry([tool]);
        var agent = BuildAgent(handler, registry, out _, maxRounds: 3);

        var result = await agent.AnswerAsync("kérdés", Ctx, default);

        result.ToolRoundsUsed.Should().Be(3);
        result.Answer.Should().Contain("túl sok lépés");
        handler.CallCount.Should().Be(3); // NEVER more than MaxToolRounds LLM calls
        await tool.Received(3).ExecuteAsync(Arg.Any<JsonElement>(), Ctx, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnswerAsync_UnknownToolName_FeedsErrorBackAndContinues()
    {
        var handler = new SequencedChatHandler(
            ToolCallResponse("nonexistent_tool", new { }),
            FinalAnswerResponse("Nincs ilyen eszközöm, de a rendelkezésre álló adatokból nem tudok választ adni."));
        var registry = new ReadOnlyToolRegistry([]); // registry is empty — the called tool is unknown
        var agent = BuildAgent(handler, registry, out var auditLogger);

        var result = await agent.AnswerAsync("kérdés", Ctx, default);

        result.Answer.Should().Contain("Nincs ilyen eszközöm");
        handler.CallCount.Should().Be(2); // loop continued instead of crashing
        await auditLogger.Received(1).LogAsync(
            AuditAction.AiCall, Ctx.UserAccountId, "ReadOnlyTool:nonexistent_tool",
            Arg.Any<Guid?>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnswerAsync_ToolThrows_CatchesAndAuditsFailureInsteadOfPropagating()
    {
        var throwingTool = Substitute.For<IReadOnlyTool>();
        throwingTool.Name.Returns("search_documents");
        throwingTool.Description.Returns("teszt tool");
        throwingTool.JsonSchema.Returns(JsonDocument.Parse("{}").RootElement);
        throwingTool.ExecuteAsync(Arg.Any<JsonElement>(), Arg.Any<ToolExecutionContext>(), Arg.Any<CancellationToken>())
            .Returns<Task<ReadOnlyToolResult>>(_ => throw new InvalidOperationException("DB down"));

        var handler = new SequencedChatHandler(
            ToolCallResponse("search_documents", new { query = "x" }),
            FinalAnswerResponse("Nem sikerült elegendő adatot találnom."));
        var registry = new ReadOnlyToolRegistry([throwingTool]);
        var agent = BuildAgent(handler, registry, out var auditLogger);

        var result = await agent.AnswerAsync("kérdés", Ctx, default);

        result.Answer.Should().Be("Nem sikerült elegendő adatot találnom.");
        await auditLogger.Received(1).LogAsync(
            AuditAction.AiCall, Ctx.UserAccountId, "ReadOnlyTool:search_documents",
            Arg.Any<Guid?>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }
}
