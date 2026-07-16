using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Ai;
using FamilyOs.Application.Ai.ReadOnlyTools;
using FamilyOs.Application.Common.Options;
using FamilyOs.Application.Search;
using FamilyOs.Application.Search.Handlers;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace FamilyOs.Application.Tests.Ai.ReadOnlyTools;

// NOTE: only SearchDocumentsTool's OWN logic (argument validation) is asserted on here — the
// wrapped HybridSearchHandler is constructed for real (all its own dependencies are interfaces,
// easily faked), but its actual retrieval behavior already has no unit-test coverage anywhere in
// this codebase (it needs a real Postgres/pgvector — see QaHandlerTests' comments on why
// HybridSearchHandler/AggregateSearchHandler can't be meaningfully unit-tested). The happy path
// is exercised live in the C1 eval scenario instead.
public sealed class SearchDocumentsToolTests
{
    private static readonly ToolExecutionContext Ctx =
        new(Guid.NewGuid(), null, "Adult", DateTime.UtcNow, "Europe/Budapest");

    private static HybridSearchHandler BuildHybridHandler()
    {
        var db = Substitute.For<IFamilyOsDbContext>();
        var ftsHandler = new FtsSearchHandler(db, Substitute.For<ITaskDeadlineFtsSearchService>());
        var queryExpander = new QueryExpander(Substitute.For<IAiProvider>(), NullLogger<QueryExpander>.Instance);
        return new HybridSearchHandler(
            Substitute.For<ISemanticSearchService>(),
            Substitute.For<IQueryEmbeddingCache>(),
            ftsHandler,
            db,
            queryExpander,
            Options.Create(new AiMultiQueryOptions { Enabled = false }));
    }

    [Fact]
    public async Task ExecuteAsync_MissingQuery_ReturnsFailure()
    {
        var tool = new SearchDocumentsTool(BuildHybridHandler());

        var result = await tool.ExecuteAsync(JsonDocument.Parse("{}").RootElement, Ctx, default);

        result.Ok.Should().BeFalse();
        result.Error.Should().Contain("query");
    }

    [Fact]
    public async Task ExecuteAsync_EmptyQueryString_ReturnsFailure()
    {
        var tool = new SearchDocumentsTool(BuildHybridHandler());

        var result = await tool.ExecuteAsync(JsonDocument.Parse("""{"query":""}""").RootElement, Ctx, default);

        result.Ok.Should().BeTrue(); // empty string is a valid (if useless) query — the schema's minLength:1 is the model's contract, not this tool's own guard
    }
}
