using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Ai.ReadOnlyTools;
using FamilyOs.Application.Common.Authorization;
using FamilyOs.Application.Tests.Common;
using FamilyOs.Domain.Entities;
using FamilyOs.Domain.Enums;
using NSubstitute;

namespace FamilyOs.Application.Tests.Ai.ReadOnlyTools;

public sealed class GetDocumentSummaryToolTests
{
    private static readonly ToolExecutionContext Ctx =
        new(Guid.NewGuid(), null, "Adult", DateTime.UtcNow, "Europe/Budapest");

    private static Document CreateDocument() =>
        Document.Create("Biztosítási kötvény", "file.pdf", "application/pdf", 100, "/tmp/x", "sha",
            SourceType.Upload, Origin.Manual, Guid.NewGuid());

    private static IFamilyOsDbContext BuildDb(List<Document> documents, List<DocumentSummary> summaries)
    {
        var db = Substitute.For<IFamilyOsDbContext>();
        var documentSet = MockDbSet.Create(documents);
        var summarySet = MockDbSet.Create(summaries);
        db.Documents.Returns(documentSet);
        db.DocumentSummaries.Returns(summarySet);
        return db;
    }

    [Fact]
    public async Task ExecuteAsync_ReadableDocumentWithSummary_ReturnsSummary()
    {
        var doc = CreateDocument();
        var summary = DocumentSummary.Create(doc.Id, "Ez egy CASCO biztosítás 2027-ig.", "model", "v1");
        var db = BuildDb([doc], [summary]);
        var auth = Substitute.For<IFamilyOsAuthorizationService>();
        auth.CanReadDocument(doc).Returns(true);
        var tool = new GetDocumentSummaryTool(db, auth);

        var result = await tool.ExecuteAsync(
            JsonDocument.Parse($$"""{"documentId":"{{doc.Id}}"}""").RootElement, Ctx, default);

        result.Ok.Should().BeTrue();
        result.ResultJson.Should().Contain("CASCO");
        result.SourceIds.Should().ContainSingle().Which.Should().Be(doc.Id.ToString());
    }

    [Fact]
    public async Task ExecuteAsync_ForeignPrivateDocument_ReturnsFailureWithoutLeakingExistence()
    {
        var doc = CreateDocument();
        var db = BuildDb([doc], []);
        var auth = Substitute.For<IFamilyOsAuthorizationService>();
        auth.CanReadDocument(doc).Returns(false); // e.g. Child role, unrelated private doc
        var tool = new GetDocumentSummaryTool(db, auth);

        var result = await tool.ExecuteAsync(
            JsonDocument.Parse($$"""{"documentId":"{{doc.Id}}"}""").RootElement, Ctx, default);

        result.Ok.Should().BeFalse();
        result.Error.Should().NotBeNull();
    }

    [Fact]
    public async Task ExecuteAsync_UnknownDocumentId_ReturnsFailure()
    {
        var db = BuildDb([], []);
        var auth = Substitute.For<IFamilyOsAuthorizationService>();
        var tool = new GetDocumentSummaryTool(db, auth);

        var result = await tool.ExecuteAsync(
            JsonDocument.Parse($$"""{"documentId":"{{Guid.NewGuid()}}"}""").RootElement, Ctx, default);

        result.Ok.Should().BeFalse();
    }

    [Fact]
    public async Task ExecuteAsync_NoCurrentSummaryYet_ReturnsOkWithNullSummaryNote()
    {
        var doc = CreateDocument();
        var db = BuildDb([doc], []);
        var auth = Substitute.For<IFamilyOsAuthorizationService>();
        auth.CanReadDocument(doc).Returns(true);
        var tool = new GetDocumentSummaryTool(db, auth);

        var result = await tool.ExecuteAsync(
            JsonDocument.Parse($$"""{"documentId":"{{doc.Id}}"}""").RootElement, Ctx, default);

        result.Ok.Should().BeTrue();
        result.ResultJson.Should().Contain("note");
    }
}
