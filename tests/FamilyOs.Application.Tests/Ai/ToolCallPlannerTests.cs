using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Ai;
using FamilyOs.Application.Ai.Tools;
using FamilyOs.Application.Common.Abstractions;
using FamilyOs.Application.Common.Ai;
using FamilyOs.Application.Common.Authorization;
using FamilyOs.Application.Search.Dtos;
using FamilyOs.Application.Tests.Common;
using FamilyOs.Domain.Enums;
using MediatR;
using NSubstitute;

namespace FamilyOs.Application.Tests.Ai;

public sealed class ToolCallPlannerTests
{
    private static readonly ToolExecutionContext Ctx =
        new(Guid.NewGuid(), null, "Adult", DateTime.UtcNow, "Europe/Budapest");

    private static ITool FakeTool(ToolResolution resolution) => FakeTool("create_reminder", resolution);

    private static ITool FakeTool(string name, ToolResolution resolution)
    {
        var tool = Substitute.For<ITool>();
        tool.Name.Returns(name);
        tool.Description.Returns("teszt tool");
        tool.JsonSchema.Returns(JsonDocument.Parse("""
            {"type":"object","additionalProperties":false,"required":["anchorRef"],
             "properties":{"anchorRef":{"type":"string","minLength":1,"maxLength":50}}}
            """).RootElement);
        tool.ResolveAsync(Arg.Any<JsonElement>(), Arg.Any<ToolExecutionContext>(), Arg.Any<CancellationToken>())
            .Returns(resolution);
        return tool;
    }

    private static ToolCallPlanner BuildPlanner(IAiProvider aiProvider, ITool tool, out IAuditLogger auditLogger) =>
        BuildPlanner(aiProvider, [tool], out auditLogger);

    private static ToolCallPlanner BuildPlanner(IAiProvider aiProvider, IReadOnlyList<ITool> tools, out IAuditLogger auditLogger)
    {
        var registry = new ToolRegistry(tools);
        var tokenService = new ToolCallTokenService(
            new ToolCallTokenOptions { FeatureEnabled = true, SigningKey = "test-key-0123456789", TtlSeconds = 600 });
        auditLogger = Substitute.For<IAuditLogger>();
        return new ToolCallPlanner(aiProvider, registry, tokenService, auditLogger);
    }

    [Fact]
    public async Task PlanAsync_ActionNone_FallsBackToQa()
    {
        var provider = new SequencedAiProvider("""{"action":"none","reason":"kérdés, nem utasítás"}""");
        var tool = FakeTool(new ToolResolution(true, JsonDocument.Parse("{}").RootElement, "s", [], [], null));
        var planner = BuildPlanner(provider, tool, out _);

        var result = await planner.PlanAsync("Mikor jár le a biztosításom?", Ctx, default);

        result.Outcome.Should().Be(ToolPlanOutcome.FallbackToQa);
        result.Proposal.Should().BeNull();
    }

    [Fact]
    public async Task PlanAsync_ValidToolCallFirstTry_ReturnsReadyProposal()
    {
        var provider = new SequencedAiProvider("""
            {"action":"tool_call","tool":"create_reminder","arguments":{"anchorRef":"mosógép"},"userConfirmationText":"x"}
            """);
        var resolution = new ToolResolution(
            true, JsonDocument.Parse("""{"anchorRef":"mosógép"}""").RootElement,
            "Emlékeztetőt hozok létre.", [new ToolParamDisplay("Termék", "mosógép")], [], null);
        var tool = FakeTool(resolution);
        var planner = BuildPlanner(provider, tool, out _);

        var result = await planner.PlanAsync("Emlékeztess a mosógép garanciájára", Ctx, default);

        result.Outcome.Should().Be(ToolPlanOutcome.Ready);
        result.Proposal.Should().NotBeNull();
        result.Proposal!.ToolName.Should().Be("create_reminder");
        result.Proposal.Summary.Should().Be("Emlékeztetőt hozok létre.");
        provider.CallCount.Should().Be(1); // no retry needed
    }

    [Fact]
    public async Task PlanAsync_BadJsonThenValid_RetriesOnceAndSucceeds()
    {
        var provider = new SequencedAiProvider(
            "ez nem JSON, csak sima szöveg",
            """{"action":"tool_call","tool":"create_reminder","arguments":{"anchorRef":"mosógép"},"userConfirmationText":"x"}""");
        var resolution = new ToolResolution(
            true, JsonDocument.Parse("""{"anchorRef":"mosógép"}""").RootElement, "s", [], [], null);
        var tool = FakeTool(resolution);
        var planner = BuildPlanner(provider, tool, out _);

        var result = await planner.PlanAsync("Emlékeztess a mosógép garanciájára", Ctx, default);

        result.Outcome.Should().Be(ToolPlanOutcome.Ready);
        provider.CallCount.Should().Be(2); // exactly one retry
    }

    [Fact]
    public async Task PlanAsync_BadJsonBothTimes_ParseFailed_AndLogsAiCallFailure()
    {
        var provider = new SequencedAiProvider("teljesen érthetetlen kimenet", "még mindig érthetetlen");
        var tool = FakeTool(new ToolResolution(true, JsonDocument.Parse("{}").RootElement, "s", [], [], null));
        var planner = BuildPlanner(provider, tool, out var auditLogger);

        var result = await planner.PlanAsync("valami furcsa üzenet", Ctx, default);

        result.Outcome.Should().Be(ToolPlanOutcome.ParseFailed);
        result.Proposal.Should().BeNull();
        result.Message.Should().NotBeNullOrWhiteSpace();
        provider.CallCount.Should().Be(2);

        await auditLogger.Received(1).LogAsync(
            AuditAction.AiCall, Ctx.UserAccountId, "ToolCallPlanner",
            Arg.Any<Guid?>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PlanAsync_ResolveFails_ReturnsResolveFailedWithMessageNoProposal()
    {
        var provider = new SequencedAiProvider(
            """{"action":"tool_call","tool":"create_reminder","arguments":{"anchorRef":"ismeretlen"},"userConfirmationText":"x"}""");
        var tool = FakeTool(ToolResolution.Failure("Nem található feladatot ezzel a névvel: \"ismeretlen\"."));
        var planner = BuildPlanner(provider, tool, out _);

        var result = await planner.PlanAsync("Emlékeztess valamire", Ctx, default);

        result.Outcome.Should().Be(ToolPlanOutcome.ResolveFailed);
        result.Proposal.Should().BeNull();
        result.Message.Should().Contain("Nem található");
    }

    [Fact]
    public async Task PlanAsync_StandaloneReminderNoAnchorNamed_ReturnsReadyProposal_NotFallbackToQa()
    {
        // Regression coverage for the bug this feature fixes (ADR-0011 D5): before the
        // standalone branch existed, an instruction like "hozz létre emlékeztetőt holnapra"
        // named no task/deadline/warranty, so the model had nothing valid to fill anchorRef
        // with — the old schema's required ["anchorType","anchorRef","offsetDays"] left the
        // model no way to express this, and it fell back to plain Q&A instead of proposing a
        // reminder. This test wires the REAL CreateReminderTool (not a fake ITool) through the
        // planner so it also exercises the anchorType:"none" JSON schema branch and
        // ResolveAsync's standalone path end-to-end, not just a stubbed resolution.
        var provider = new SequencedAiProvider("""
            {"action":"tool_call","tool":"create_reminder","arguments":{"anchorType":"none","dueDate":"2026-07-13"},"userConfirmationText":"Létrehozzam az emlékeztetőt holnapra?"}
            """);

        var db = Substitute.For<IFamilyOsDbContext>();
        var auth = Substitute.For<IFamilyOsAuthorizationService>();
        var sender = Substitute.For<ISender>();
        var tool = new CreateReminderTool(sender, db, auth);

        var registry = new ToolRegistry([tool]);
        var tokenService = new ToolCallTokenService(
            new ToolCallTokenOptions { FeatureEnabled = true, SigningKey = "test-key-0123456789", TtlSeconds = 600 });
        var auditLogger = Substitute.For<IAuditLogger>();
        var planner = new ToolCallPlanner(provider, registry, tokenService, auditLogger);

        var ctx = new ToolExecutionContext(
            Guid.NewGuid(), null, "Adult", new DateTime(2026, 7, 12, 8, 0, 0, DateTimeKind.Utc), "Europe/Budapest");

        var result = await planner.PlanAsync("hozz létre emlékeztetőt holnapra", ctx, default);

        result.Outcome.Should().Be(ToolPlanOutcome.Ready);
        result.Proposal.Should().NotBeNull();
        result.Proposal!.ToolName.Should().Be("create_reminder");
        result.Proposal.Parameters.Should().Contain(d => d.Label == "Emlékeztető");
    }

    // 07-llm-melyebb-integracio B3 — clarify (max 1 round, no token/confirm-gate involvement)

    [Fact]
    public async Task PlanAsync_AmbiguousResolution_FirstRound_ReturnsClarifyNotResolveFailed()
    {
        var provider = new SequencedAiProvider("""
            {"action":"tool_call","tool":"create_reminder","arguments":{"anchorRef":"Kata"},"userConfirmationText":"x"}
            """);
        var clarifyOptions = new[] { new ToolClarifyOption("a", "Kis Kata"), new ToolClarifyOption("b", "Nagy Kata") };
        var tool = FakeTool(ToolResolution.Clarify("Több családtag is illeszkedik erre: \"Kata\". Melyikre gondol?", clarifyOptions));
        var planner = BuildPlanner(provider, tool, out _);

        var result = await planner.PlanAsync("emlékeztess Katára", Ctx, default);

        result.Outcome.Should().Be(ToolPlanOutcome.Clarify);
        result.Proposal.Should().BeNull();
        result.Message.Should().Contain("Több családtag");
        result.ClarifyOptions.Should().NotBeNull();
        result.ClarifyOptions!.Select(o => (o.Label, o.Ref)).Should().BeEquivalentTo(
            [("a", "Kis Kata"), ("b", "Nagy Kata")]);
    }

    [Fact]
    public async Task PlanAsync_AmbiguousResolution_SecondRoundWithConversation_FallsBackToResolveFailed()
    {
        // Max 1 clarify-kör kérdésenként (B3): if the tool is STILL ambiguous once a
        // conversation (i.e. a prior clarify answer) is already present, don't ask again —
        // fall back to the plain ResolveFailed message.
        var provider = new SequencedAiProvider("""
            {"action":"tool_call","tool":"create_reminder","arguments":{"anchorRef":"Kata"},"userConfirmationText":"x"}
            """);
        var clarifyOptions = new[] { new ToolClarifyOption("a", "Kis Kata"), new ToolClarifyOption("b", "Nagy Kata") };
        var tool = FakeTool(ToolResolution.Clarify("Több családtag is illeszkedik erre: \"Kata\". Melyikre gondol?", clarifyOptions));
        var planner = BuildPlanner(provider, tool, out _);
        var conversation = new[] { new ConversationTurn("emlékeztess Katára", "Több családtag is illeszkedik: Kis Kata vagy Nagy Kata?", []) };

        var result = await planner.PlanAsync("Kis Kata", Ctx, default, conversation);

        result.Outcome.Should().Be(ToolPlanOutcome.ResolveFailed);
        result.ClarifyOptions.Should().BeNull();
        result.Message.Should().Contain("Több családtag");
    }

    [Fact]
    public async Task PlanAsync_WithConversation_StitchesPriorTurnIntoPrompt()
    {
        var capturingProvider = new CapturingAiProvider("""
            {"action":"tool_call","tool":"create_reminder","arguments":{"anchorRef":"Kis Kata"},"userConfirmationText":"x"}
            """);
        var resolution = new ToolResolution(
            true, JsonDocument.Parse("""{"anchorRef":"Kis Kata"}""").RootElement, "s", [], [], null);
        var tool = FakeTool(resolution);
        var planner = BuildPlanner(capturingProvider, tool, out _);
        var conversation = new[] { new ConversationTurn("emlékeztess Katára", "Több családtag is illeszkedik: Kis Kata vagy Nagy Kata?", []) };

        var result = await planner.PlanAsync("Kis Kata", Ctx, default, conversation);

        result.Outcome.Should().Be(ToolPlanOutcome.Ready);
        capturingProvider.LastUserPrompt.Should().Contain("emlékeztess Katára");
        capturingProvider.LastUserPrompt.Should().Contain("Kis Kata vagy Nagy Kata");
        capturingProvider.LastUserPrompt.Should().Contain("Kis Kata");
    }

    // 07-llm-melyebb-integracio C2 — chained batch proposals (max 3, per-item tokens)

    [Fact]
    public async Task PlanAsync_TwoChainedToolCalls_ReturnsBatchReadyWithBothProposals()
    {
        var provider = new SequencedAiProvider("""
            {"action":"tool_calls","calls":[
                {"tool":"create_deadline","arguments":{"anchorRef":"fogorvos"}},
                {"tool":"create_reminder","arguments":{"anchorRef":"fogorvos"}}
            ]}
            """);
        var deadlineTool = FakeTool("create_deadline",
            new ToolResolution(true, JsonDocument.Parse("""{"anchorRef":"fogorvos"}""").RootElement,
                "Határidőt hozok létre: fogorvos.", [], [], null));
        var reminderTool = FakeTool("create_reminder",
            new ToolResolution(true, JsonDocument.Parse("""{"anchorRef":"fogorvos"}""").RootElement,
                "Emlékeztetőt hozok létre a fogorvoshoz.", [], [], null));
        var planner = BuildPlanner(provider, [deadlineTool, reminderTool], out _);

        var result = await planner.PlanAsync("vegyél fel egy fogorvosi határidőt, és állíts be hozzá egy emlékeztetőt is", Ctx, default);

        result.Outcome.Should().Be(ToolPlanOutcome.BatchReady);
        result.Proposal.Should().BeNull();
        result.BatchProposal.Should().NotBeNull();
        result.BatchProposal!.Items.Should().HaveCount(2);
        result.BatchProposal.Items[0].ToolName.Should().Be("create_deadline");
        result.BatchProposal.Items[1].ToolName.Should().Be("create_reminder");
        // Each item gets its OWN token (no shared batch token, C2 "Tilos").
        result.BatchProposal.Items[0].ProposalToken.Should().NotBe(result.BatchProposal.Items[1].ProposalToken);
    }

    [Fact]
    public async Task PlanAsync_BatchOneItemFailsResolve_ReturnsResolveFailedNotPartialBatch()
    {
        var provider = new SequencedAiProvider("""
            {"action":"tool_calls","calls":[
                {"tool":"create_deadline","arguments":{"anchorRef":"fogorvos"}},
                {"tool":"create_reminder","arguments":{"anchorRef":"ismeretlen"}}
            ]}
            """);
        var deadlineTool = FakeTool("create_deadline",
            new ToolResolution(true, JsonDocument.Parse("""{"anchorRef":"fogorvos"}""").RootElement, "s", [], [], null));
        var reminderTool = FakeTool("create_reminder",
            ToolResolution.Failure("Nem található feladatot ezzel a névvel: \"ismeretlen\"."));
        var planner = BuildPlanner(provider, [deadlineTool, reminderTool], out _);

        var result = await planner.PlanAsync("vegyél fel egy fogorvosi határidőt, és emlékeztess ismeretlenre", Ctx, default);

        result.Outcome.Should().Be(ToolPlanOutcome.ResolveFailed);
        result.Proposal.Should().BeNull();
        result.BatchProposal.Should().BeNull();
        result.Message.Should().Contain("Nem található");
    }

    [Fact]
    public async Task PlanAsync_BatchExceedsMaxSize_ParseFailed()
    {
        const string fourItemBatch = """
            {"action":"tool_calls","calls":[
                {"tool":"create_deadline","arguments":{"anchorRef":"a"}},
                {"tool":"create_deadline","arguments":{"anchorRef":"b"}},
                {"tool":"create_deadline","arguments":{"anchorRef":"c"}},
                {"tool":"create_deadline","arguments":{"anchorRef":"d"}}
            ]}
            """;
        var provider = new SequencedAiProvider(fourItemBatch, fourItemBatch);
        var deadlineTool = FakeTool("create_deadline",
            new ToolResolution(true, JsonDocument.Parse("{}").RootElement, "s", [], [], null));
        var planner = BuildPlanner(provider, [deadlineTool], out _);

        var result = await planner.PlanAsync("négy különálló határidőt vegyél fel", Ctx, default);

        result.Outcome.Should().Be(ToolPlanOutcome.ParseFailed);
        result.BatchProposal.Should().BeNull();
        provider.CallCount.Should().Be(2); // one corrective retry, still over the limit
    }

    private sealed class CapturingAiProvider(string response) : IAiProvider
    {
        public string? LastUserPrompt { get; private set; }
        public string ProviderName => "capturing-test-stub";
        public AiCapabilities Capabilities => AiCapabilities.JsonMode;

        public Task<AiCompletion> CompleteAsync(AiPrompt prompt, CancellationToken ct = default)
        {
            LastUserPrompt = prompt.UserPrompt;
            return Task.FromResult(new AiCompletion(response, 10, 10, "capturing-test-stub"));
        }
    }
}
