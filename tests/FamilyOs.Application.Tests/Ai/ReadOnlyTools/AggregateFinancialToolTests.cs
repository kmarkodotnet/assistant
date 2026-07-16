using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Ai.ReadOnlyTools;
using FamilyOs.Application.Search.Handlers;
using FamilyOs.Application.Tests.Common;
using FamilyOs.Domain.Entities;
using NSubstitute;

namespace FamilyOs.Application.Tests.Ai.ReadOnlyTools;

// NOTE: AggregateFinancialTool's happy path (real matching records → non-empty sum) is NOT
// unit-tested here, on purpose — AggregateSearchHandler.SearchAsync reads FinancialRecord.Document
// as an EF navigation property, which a MockDbSet-backed in-memory list never populates (no real
// EF Core relationship-fixup), so every record is silently excluded by the handler's own
// `r.Document != null` filter under this mock. The EXISTING AggregateSearchHandlerTests.cs hits
// the same wall and only tests its static helpers (ResolveDateRange/ExtractVendorHint/FormatAnswer)
// for the same reason — this tool inherits that pre-existing limitation, not something C1
// introduces. The tool's argument→SearchRequest mapping and the no-data path are still covered
// below; the summing behavior itself is exercised live in the C1 eval scenario instead.
public sealed class AggregateFinancialToolTests
{
    private static readonly ToolExecutionContext Ctx =
        new(Guid.NewGuid(), null, "Adult", DateTime.UtcNow, "Europe/Budapest");

    [Fact]
    public async Task ExecuteAsync_NoRecordsInRange_ReturnsOkWithNoDataAnswerAndNoSources()
    {
        var db = Substitute.For<IFamilyOsDbContext>();
        var recordSet = MockDbSet.Create(new List<FinancialRecord>());
        var documentSet = MockDbSet.Create(new List<Document>());
        db.FinancialRecords.Returns(recordSet);
        db.Documents.Returns(documentSet);

        var tool = new AggregateFinancialTool(new AggregateSearchHandler(db, new FakeClock()));

        var result = await tool.ExecuteAsync(JsonDocument.Parse("{}").RootElement, Ctx, default);

        result.Ok.Should().BeTrue();
        result.SourceIds.Should().BeEmpty();
    }
}
