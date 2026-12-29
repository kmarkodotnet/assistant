using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Ai;
using FamilyOs.Application.Common.Options;
using FamilyOs.Application.Search.Dtos;
using FamilyOs.Application.Search.Handlers;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace FamilyOs.Application.Tests.Search;

/// <summary>
/// 07-llm-melyebb-integracio C1 review, second-opinion finding: a missing role claim must fail
/// closed (require re-login), not silently default to "Adult" — the same reasoning already
/// applied in ConfirmToolCallCommandHandler. A fail-open default here would have let a malformed
/// session read non-private family data through search_documents/aggregate_financial while the
/// CanReadTask/CanReadDeadline-backed tools still failed closed for the same session.
/// </summary>
public sealed class AgentSearchHandlerTests
{
    private static AgentSearchHandler BuildHandler(IReadOnlyAgentService? agentService = null, bool enabled = true) =>
        new(
            agentService ?? Substitute.For<IReadOnlyAgentService>(),
            Options.Create(new AppOptions()),
            Options.Create(new AiAgentOptions { Enabled = enabled }));

    [Fact]
    public async Task SearchAsync_MissingRole_FailsClosedWithoutCallingAgent()
    {
        var agentService = Substitute.For<IReadOnlyAgentService>();
        var handler = BuildHandler(agentService);

        var response = await handler.SearchAsync(
            new SearchRequest { Query = "kérdés" }, userId: Guid.NewGuid(), familyMemberId: null, role: null, CancellationToken.None);

        response.ModeUsed.Should().Be(SearchMode.Agent);
        response.Answer.Should().Contain("Kérjük, jelentkezzen be újra");
        await agentService.DidNotReceiveWithAnyArgs().AnswerAsync(default!, default!, default);
    }

    [Fact]
    public async Task SearchAsync_MissingUserId_ReturnsLoginRequiredWithoutCallingAgent()
    {
        var agentService = Substitute.For<IReadOnlyAgentService>();
        var handler = BuildHandler(agentService);

        var response = await handler.SearchAsync(
            new SearchRequest { Query = "kérdés" }, userId: null, familyMemberId: null, role: "Adult", CancellationToken.None);

        response.ModeUsed.Should().Be(SearchMode.Agent);
        await agentService.DidNotReceiveWithAnyArgs().AnswerAsync(default!, default!, default);
    }

    [Fact]
    public async Task SearchAsync_ValidRole_CallsAgentAndReturnsItsAnswer()
    {
        var agentService = Substitute.For<IReadOnlyAgentService>();
        agentService.AnswerAsync(Arg.Any<string>(), Arg.Any<ToolExecutionContext>(), Arg.Any<CancellationToken>())
            .Returns(new AgentAnswerResult("A válasz.", ["doc-1"], 0.8, 2));
        var handler = BuildHandler(agentService);

        var response = await handler.SearchAsync(
            new SearchRequest { Query = "kérdés" }, userId: Guid.NewGuid(), familyMemberId: null, role: "Adult", CancellationToken.None);

        response.Answer.Should().Be("A válasz.");
        response.AnswerSources.Should().Contain("doc-1");
    }
}
