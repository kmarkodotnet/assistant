using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Search.Dtos;
using FamilyOs.Application.Search.Handlers;
using FamilyOs.Domain.Entities;
using FamilyOs.Domain.Enums;
using FluentAssertions;

namespace FamilyOs.Api.IntegrationTests.Search;

/// <summary>
/// 07-llm-melyebb-integracio C1 review, second-opinion finding: the Child-role RBAC fix in
/// AggregateSearchHandler (a301d53) shipped with no automated coverage of the actual boundary it
/// changed (MockDbSet can't populate FinancialRecord.Document, so it's untestable at the unit
/// level — see AggregateSearchHandlerTests/AggregateFinancialToolTests). Mirrors
/// SemanticSearchRbacTests' pattern: real Postgres, direct handler calls, no LLM/HTTP layer
/// needed since the RBAC predicate lives entirely in the EF query.
/// </summary>
[Trait("Category", "Integration")]
[Collection("IntegrationTests")]
public sealed class AggregateSearchHandlerRbacTests(FamilyOsTestFixture fixture)
{
    private static SearchRequest BuildRequest() => new() { Query = "mennyit fizettünk" };

    private async Task<(FamilyMember RelatedMember, FinancialRecord Record)> SeedRecordAsync(bool isPrivate)
    {
        var db = fixture.ResolveService<IFamilyOsDbContext>();

        var ownerMember = FamilyMember.Create("Szülő3", Relation.Self);
        var relatedMember = FamilyMember.Create("Testvér3", Relation.Child);
        db.FamilyMembers.Add(ownerMember);
        db.FamilyMembers.Add(relatedMember);

        var owner = UserAccount.Create(
            familyMemberId: ownerMember.Id,
            googleSubject: $"google_{Guid.NewGuid():N}",
            email: $"{Guid.NewGuid():N}@test.local",
            displayName: "Szülő3",
            role: UserRole.Adult);
        db.UserAccounts.Add(owner);
        await db.SaveChangesAsync(CancellationToken.None);

        var document = Document.Create(
            title: "Villanyszámla",
            originalFileName: "villany.pdf",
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
            recordType: null,
            vendor: "TestVendorXYZ",
            amount: 12345m,
            currency: "HUF",
            issueDate: DateOnly.FromDateTime(DateTime.UtcNow),
            dueDate: null,
            isPaid: null,
            recurrencePeriod: null,
            relatedFamilyMemberId: relatedMember.Id);
        db.FinancialRecords.Add(record);
        await db.SaveChangesAsync(CancellationToken.None);

        return (relatedMember, record);
    }

    [Fact]
    public async Task Child_NotRelatedToRecord_DoesNotSeeIt()
    {
        var (_, record) = await SeedRecordAsync(isPrivate: false);
        var handler = fixture.ResolveService<AggregateSearchHandler>();

        var response = await handler.SearchAsync(
            BuildRequest(), userId: Guid.NewGuid(), CancellationToken.None, role: "Child", familyMemberId: Guid.NewGuid());

        (response.AnswerSources ?? []).Should().NotContain(record.Id.ToString());
    }

    [Fact]
    public async Task Child_RelatedToRecord_SeesIt()
    {
        var (relatedMember, record) = await SeedRecordAsync(isPrivate: false);
        var handler = fixture.ResolveService<AggregateSearchHandler>();

        var response = await handler.SearchAsync(
            BuildRequest(), userId: Guid.NewGuid(), CancellationToken.None, role: "Child", familyMemberId: relatedMember.Id);

        (response.AnswerSources ?? []).Should().Contain(record.Id.ToString());
    }

    [Fact]
    public async Task Child_PrivateRecordEvenIfRelated_DoesNotSeeIt()
    {
        var (relatedMember, record) = await SeedRecordAsync(isPrivate: true);
        var handler = fixture.ResolveService<AggregateSearchHandler>();

        var response = await handler.SearchAsync(
            BuildRequest(), userId: Guid.NewGuid(), CancellationToken.None, role: "Child", familyMemberId: relatedMember.Id);

        (response.AnswerSources ?? []).Should().NotContain(record.Id.ToString());
    }

    [Fact]
    public async Task Adult_NonOwnerNonPrivate_SeesIt()
    {
        var (_, record) = await SeedRecordAsync(isPrivate: false);
        var handler = fixture.ResolveService<AggregateSearchHandler>();

        var response = await handler.SearchAsync(
            BuildRequest(), userId: Guid.NewGuid(), CancellationToken.None, role: "Adult", familyMemberId: null);

        (response.AnswerSources ?? []).Should().Contain(record.Id.ToString());
    }

    [Fact]
    public async Task Admin_AlwaysSeesRecord_EvenPrivate()
    {
        var (_, record) = await SeedRecordAsync(isPrivate: true);
        var handler = fixture.ResolveService<AggregateSearchHandler>();

        var response = await handler.SearchAsync(
            BuildRequest(), userId: Guid.NewGuid(), CancellationToken.None, role: "Admin", familyMemberId: Guid.NewGuid());

        (response.AnswerSources ?? []).Should().Contain(record.Id.ToString());
    }
}
