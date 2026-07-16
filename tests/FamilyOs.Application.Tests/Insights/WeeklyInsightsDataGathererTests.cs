using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Insights;
using FamilyOs.Application.Tests.Common;
using FamilyOs.Domain.Entities;
using FamilyOs.Domain.Enums;
using NSubstitute;

namespace FamilyOs.Application.Tests.Insights;

/// <summary>
/// 07-llm-melyebb-integracio C3 — RBAC for the document/deadline window mirrors the canonical
/// formula (SemanticSearchService / FamilyOsAuthorizationService / AggregateSearchHandler). The
/// financial-summary aggregation is NOT covered here — like AggregateSearchHandlerTests, it
/// needs FinancialRecord.Document's EF navigation, which MockDbSet never populates (private
/// setter, no real relationship-fixup) — see WeeklyInsightsDataGathererRbacTests
/// (Postgres-backed integration test) for that path.
/// </summary>
public sealed class WeeklyInsightsDataGathererTests
{
    private static readonly Guid RelatedMemberId = Guid.NewGuid();
    private static readonly Guid OtherMemberId = Guid.NewGuid();
    private static readonly Guid OwnerUserId = Guid.NewGuid();
    private static readonly DateTime Now = new(2026, 7, 16, 8, 0, 0, DateTimeKind.Utc);

    private static IFamilyOsDbContext BuildDb(
        IReadOnlyList<Document>? documents = null, IReadOnlyList<Deadline>? deadlines = null)
    {
        var db = Substitute.For<IFamilyOsDbContext>();
        var documentSet = MockDbSet.Create(documents?.ToList() ?? []);
        var deadlineSet = MockDbSet.Create(deadlines?.ToList() ?? []);
        var financialRecordSet = MockDbSet.Create(new List<FinancialRecord>());
        db.Documents.Returns(documentSet);
        db.Deadlines.Returns(deadlineSet);
        db.FinancialRecords.Returns(financialRecordSet);
        return db;
    }

    [Fact]
    public async Task GatherAsync_Child_OnlySeesNonPrivateDocumentsRelatedToOwnFamilyMember()
    {
        var visible = Document.Create("Bizonyítvány", "b.pdf", "application/pdf", 100, "/tmp/b.pdf",
            Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"), SourceType.Upload, Origin.Manual,
            OwnerUserId, relatedFamilyMemberId: RelatedMemberId, isPrivate: false);
        var otherMembersDoc = Document.Create("Másik lelet", "m.pdf", "application/pdf", 100, "/tmp/m.pdf",
            Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"), SourceType.Upload, Origin.Manual,
            OwnerUserId, relatedFamilyMemberId: OtherMemberId, isPrivate: false);
        var privateDoc = Document.Create("Titkos", "t.pdf", "application/pdf", 100, "/tmp/t.pdf",
            Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"), SourceType.Upload, Origin.Manual,
            OwnerUserId, relatedFamilyMemberId: RelatedMemberId, isPrivate: true);

        var db = BuildDb(documents: [visible, otherMembersDoc, privateDoc]);
        var gatherer = new WeeklyInsightsDataGatherer(db);

        var result = await gatherer.GatherAsync(Guid.NewGuid(), "Child", RelatedMemberId, Now, 7, default);

        result.NewDocuments.Should().ContainSingle().Which.Id.Should().Be(visible.Id);
    }

    [Fact]
    public async Task GatherAsync_Adult_SeesNonPrivateAndOwnDocuments()
    {
        var nonPrivate = Document.Create("Közös", "a.pdf", "application/pdf", 100, "/tmp/a.pdf",
            Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"), SourceType.Upload, Origin.Manual,
            OwnerUserId, isPrivate: false);
        var someoneElsesPrivate = Document.Create("Idegen titkos", "b.pdf", "application/pdf", 100, "/tmp/b.pdf",
            Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"), SourceType.Upload, Origin.Manual,
            Guid.NewGuid(), isPrivate: true);

        var db = BuildDb(documents: [nonPrivate, someoneElsesPrivate]);
        var gatherer = new WeeklyInsightsDataGatherer(db);

        var result = await gatherer.GatherAsync(OwnerUserId, "Adult", null, Now, 7, default);

        result.NewDocuments.Should().ContainSingle().Which.Id.Should().Be(nonPrivate.Id);
    }

    [Fact]
    public async Task GatherAsync_OutsideLookbackWindow_DocumentExcluded()
    {
        var old = Document.Create("Régi", "r.pdf", "application/pdf", 100, "/tmp/r.pdf",
            Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"), SourceType.Upload, Origin.Manual,
            OwnerUserId, isPrivate: false);
        // CreatedUtc is set to DateTime.UtcNow by Document.Create — force it to fall outside a
        // narrow lookback window by using a huge Now offset instead of mutating CreatedUtc
        // directly (private setter, no test-only backdoor — matches other tests' approach).
        var db = BuildDb(documents: [old]);
        var gatherer = new WeeklyInsightsDataGatherer(db);

        var result = await gatherer.GatherAsync(OwnerUserId, "Adult", null, Now.AddYears(1), 7, default);

        result.NewDocuments.Should().BeEmpty();
    }

    [Fact]
    public async Task GatherAsync_Child_OnlySeesDeadlinesRelatedToOwnFamilyMember()
    {
        var visible = Deadline.Create("Fogorvos", Now.AddDays(3), OwnerUserId, relatedFamilyMemberId: RelatedMemberId);
        var otherMembers = Deadline.Create("Másik", Now.AddDays(3), OwnerUserId, relatedFamilyMemberId: OtherMemberId);

        var db = BuildDb(deadlines: [visible, otherMembers]);
        var gatherer = new WeeklyInsightsDataGatherer(db);

        var result = await gatherer.GatherAsync(Guid.NewGuid(), "Child", RelatedMemberId, Now, 7, default);

        result.UpcomingDeadlines.Should().ContainSingle().Which.Id.Should().Be(visible.Id);
    }

    [Fact]
    public async Task GatherAsync_Admin_SeesEverythingIncludingPrivate()
    {
        var privateDoc = Document.Create("Titkos", "t.pdf", "application/pdf", 100, "/tmp/t.pdf",
            Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"), SourceType.Upload, Origin.Manual,
            Guid.NewGuid(), isPrivate: true);

        var db = BuildDb(documents: [privateDoc]);
        var gatherer = new WeeklyInsightsDataGatherer(db);

        var result = await gatherer.GatherAsync(Guid.NewGuid(), "Admin", Guid.NewGuid(), Now, 7, default);

        result.NewDocuments.Should().ContainSingle();
    }

    [Fact]
    public async Task GatherAsync_NothingInWindow_IsEmptyTrue()
    {
        var db = BuildDb();
        var gatherer = new WeeklyInsightsDataGatherer(db);

        var result = await gatherer.GatherAsync(OwnerUserId, "Adult", null, Now, 7, default);

        result.IsEmpty.Should().BeTrue();
    }
}
