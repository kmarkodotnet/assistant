using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Insights;
using FamilyOs.Domain.Entities;
using FamilyOs.Domain.Enums;
using FluentAssertions;

namespace FamilyOs.Api.IntegrationTests.Insights;

/// <summary>
/// 07-llm-melyebb-integracio C3 — the financial-summary half of WeeklyInsightsDataGatherer
/// can't be unit-tested with MockDbSet (FinancialRecord.Document is a private-setter EF
/// navigation property that never populates in an in-memory list — the same pre-existing
/// limitation documented by AggregateSearchHandlerRbacTests/AggregateSearchHandlerTests).
/// Mirrors that suite's pattern: real Postgres, direct gatherer calls, no LLM involved.
/// </summary>
[Trait("Category", "Integration")]
[Collection("IntegrationTests")]
public sealed class WeeklyInsightsDataGathererRbacTests(FamilyOsTestFixture fixture)
{
    private static readonly DateTime Now = DateTime.UtcNow;

    private async Task<(FamilyMember RelatedMember, FinancialRecord Record)> SeedRecordAsync(bool isPrivate)
    {
        var db = fixture.ResolveService<IFamilyOsDbContext>();

        var ownerMember = FamilyMember.Create("Szülő4", Relation.Self);
        var relatedMember = FamilyMember.Create("Testvér4", Relation.Child);
        db.FamilyMembers.Add(ownerMember);
        db.FamilyMembers.Add(relatedMember);

        var owner = UserAccount.Create(
            familyMemberId: ownerMember.Id,
            googleSubject: $"google_{Guid.NewGuid():N}",
            email: $"{Guid.NewGuid():N}@test.local",
            displayName: "Szülő4",
            role: UserRole.Adult);
        db.UserAccounts.Add(owner);
        await db.SaveChangesAsync(CancellationToken.None);

        var document = Document.Create(
            title: "Gázszámla",
            originalFileName: "gaz.pdf",
            mimeType: "application/pdf",
            sizeBytes: 1024,
            storagePath: $"/tmp/{Guid.NewGuid()}.pdf",
            sha256: Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
            sourceType: SourceType.Upload,
            origin: Origin.Manual,
            createdByUserAccountId: owner.Id,
            relatedFamilyMemberId: relatedMember.Id,
            isPrivate: isPrivate);
        db.Documents.Add(document);
        await db.SaveChangesAsync(CancellationToken.None);

        var record = FinancialRecord.Create(document.Id, FinancialRecordType.Invoice);
        record.Patch(
            recordType: null, vendor: "GázMű", amount: 8000m, currency: "HUF",
            issueDate: DateOnly.FromDateTime(Now), dueDate: null, isPaid: null,
            recurrencePeriod: null, relatedFamilyMemberId: relatedMember.Id);
        db.FinancialRecords.Add(record);
        await db.SaveChangesAsync(CancellationToken.None);

        return (relatedMember, record);
    }

    [Fact]
    public async Task GatherAsync_Child_NotRelatedToRecord_FinancialSummaryIsNull()
    {
        await SeedRecordAsync(isPrivate: false);
        var gatherer = fixture.ResolveService<WeeklyInsightsDataGatherer>();

        var result = await gatherer.GatherAsync(Guid.NewGuid(), "Child", Guid.NewGuid(), Now, 7, CancellationToken.None);

        result.FinancialSummary.Should().BeNull();
    }

    [Fact]
    public async Task GatherAsync_Child_RelatedToRecord_SeesFinancialSummary()
    {
        var (relatedMember, record) = await SeedRecordAsync(isPrivate: false);
        var gatherer = fixture.ResolveService<WeeklyInsightsDataGatherer>();

        var result = await gatherer.GatherAsync(Guid.NewGuid(), "Child", relatedMember.Id, Now, 7, CancellationToken.None);

        result.FinancialSummary.Should().NotBeNull();
        result.FinancialSummary!.RecordIds.Should().Contain(record.Id);
        result.FinancialSummary.Total.Should().Be(8000m);
    }

    [Fact]
    public async Task GatherAsync_Child_PrivateRecordEvenIfRelated_FinancialSummaryIsNull()
    {
        var (relatedMember, _) = await SeedRecordAsync(isPrivate: true);
        var gatherer = fixture.ResolveService<WeeklyInsightsDataGatherer>();

        var result = await gatherer.GatherAsync(Guid.NewGuid(), "Child", relatedMember.Id, Now, 7, CancellationToken.None);

        result.FinancialSummary.Should().BeNull();
    }

    [Fact]
    public async Task GatherAsync_Adult_NonOwnerNonPrivate_SeesFinancialSummary()
    {
        var (_, record) = await SeedRecordAsync(isPrivate: false);
        var gatherer = fixture.ResolveService<WeeklyInsightsDataGatherer>();

        var result = await gatherer.GatherAsync(Guid.NewGuid(), "Adult", null, Now, 7, CancellationToken.None);

        result.FinancialSummary.Should().NotBeNull();
        result.FinancialSummary!.RecordIds.Should().Contain(record.Id);
    }

    [Fact]
    public async Task GatherAsync_Admin_AlwaysSeesFinancialSummary_EvenPrivate()
    {
        var (_, record) = await SeedRecordAsync(isPrivate: true);
        var gatherer = fixture.ResolveService<WeeklyInsightsDataGatherer>();

        var result = await gatherer.GatherAsync(Guid.NewGuid(), "Admin", Guid.NewGuid(), Now, 7, CancellationToken.None);

        result.FinancialSummary.Should().NotBeNull();
        result.FinancialSummary!.RecordIds.Should().Contain(record.Id);
    }
}
