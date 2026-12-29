using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Domain.Entities;
using FamilyOs.Domain.Enums;
using FluentAssertions;
using Pgvector;

namespace FamilyOs.Api.IntegrationTests.Search;

/// <summary>
/// F0 (06-ai-minoseg-vegrehajtasi-terv): reproduces and guards the Child-RBAC gap found in
/// SemanticSearchService/TaskDeadlineFtsSearchService — their raw-SQL WHERE clauses only checked
/// is_private/owner (the Adult rule), never the Child-specific family-member match that
/// FamilyOsAuthorizationService.CanReadDocument/CanReadTask enforce everywhere else (e.g.
/// ListDocumentsQueryHandler). A Child could therefore get semantic/FTS hits for another family
/// member's non-private document or task. Calls the services directly (not through the LLM/HTTP
/// layer) — the RBAC predicate lives entirely in SQL, so it doesn't need a real embedding model,
/// just a same-vector match to force a hit deterministically.
/// </summary>
[Trait("Category", "Integration")]
[Collection("IntegrationTests")]
public sealed class SemanticSearchRbacTests(FamilyOsTestFixture fixture)
{
    private static Document CreateDocument(Guid ownerId, Guid relatedFamilyMemberId) =>
        Document.Create(
            title: "Sibling orvosi lelet",
            originalFileName: "lelet.pdf",
            mimeType: "application/pdf",
            sizeBytes: 1024,
            storagePath: $"/tmp/{Guid.NewGuid()}.pdf",
            sha256: Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
            sourceType: SourceType.Upload,
            origin: Origin.Manual,
            createdByUserAccountId: ownerId,
            relatedFamilyMemberId: relatedFamilyMemberId,
            isPrivate: false);

    private async Task<(UserAccount Owner, FamilyMember RelatedMember, Document Document)> SeedDocumentAsync()
    {
        var db = fixture.ResolveService<IFamilyOsDbContext>();
        var embedder = fixture.ResolveService<IEmbedder>();

        var ownerMember = FamilyMember.Create("Szülő", Relation.Self);
        var relatedMember = FamilyMember.Create("Testvér", Relation.Child);
        db.FamilyMembers.Add(ownerMember);
        db.FamilyMembers.Add(relatedMember);

        var owner = UserAccount.Create(
            familyMemberId: ownerMember.Id,
            googleSubject: $"google_{Guid.NewGuid():N}",
            email: $"{Guid.NewGuid():N}@test.local",
            displayName: "Szülő",
            role: UserRole.Adult);
        db.UserAccounts.Add(owner);

        // Document.CreatedByUserAccountId has a DB-level FK but no EF navigation, so EF Core
        // can't topologically order it against UserAccount in a single SaveChanges — needs its
        // own round-trip once the owner row actually exists.
        await db.SaveChangesAsync(CancellationToken.None);

        var document = CreateDocument(owner.Id, relatedMember.Id);
        db.Documents.Add(document);

        var vector = new Vector(Enumerable.Repeat(1f, embedder.Dimensions).ToArray());
        var chunk = DocumentChunk.Create(document.Id, 0, "A testvér orvosi lelete a fogorvosnál.");
        chunk.SetEmbedding(vector, embedder.ModelName);
        db.DocumentChunks.Add(chunk);

        await db.SaveChangesAsync(CancellationToken.None);

        return (owner, relatedMember, document);
    }

    [Fact]
    public async Task SemanticSearch_ChildNotRelatedToDocument_DoesNotReturnIt()
    {
        var (owner, _, document) = await SeedDocumentAsync();
        var embedder = fixture.ResolveService<IEmbedder>();
        var semanticSearch = fixture.ResolveService<ISemanticSearchService>();
        var queryVector = Enumerable.Repeat(1f, embedder.Dimensions).ToArray();

        // Child is authenticated, but their OWN family member is not the document's related one.
        var childFamilyMemberId = Guid.NewGuid();
        var hits = await semanticSearch.SearchAsync(
            queryVector, limit: 10, userId: Guid.NewGuid(), role: "Child", familyMemberId: childFamilyMemberId,
            minSimilarity: 0.0, ct: CancellationToken.None);

        hits.Should().NotContain(h => h.EntityId == document.Id);

        // Sanity: an Adult who doesn't own it still sees it (non-private) — proves the query
        // isn't just returning nothing for everyone.
        var adultHits = await semanticSearch.SearchAsync(
            queryVector, limit: 10, userId: Guid.NewGuid(), role: "Adult", familyMemberId: null,
            minSimilarity: 0.0, ct: CancellationToken.None);
        adultHits.Should().Contain(h => h.EntityId == document.Id);
    }

    [Fact]
    public async Task SemanticSearch_ChildRelatedToDocument_ReturnsIt()
    {
        var (_, relatedMember, document) = await SeedDocumentAsync();
        var embedder = fixture.ResolveService<IEmbedder>();
        var semanticSearch = fixture.ResolveService<ISemanticSearchService>();
        var queryVector = Enumerable.Repeat(1f, embedder.Dimensions).ToArray();

        var hits = await semanticSearch.SearchAsync(
            queryVector, limit: 10, userId: Guid.NewGuid(), role: "Child", familyMemberId: relatedMember.Id,
            minSimilarity: 0.0, ct: CancellationToken.None);

        hits.Should().Contain(h => h.EntityId == document.Id);
    }

    [Fact]
    public async Task SemanticSearch_AdminAlwaysSeesDocument()
    {
        var (_, _, document) = await SeedDocumentAsync();
        var embedder = fixture.ResolveService<IEmbedder>();
        var semanticSearch = fixture.ResolveService<ISemanticSearchService>();
        var queryVector = Enumerable.Repeat(1f, embedder.Dimensions).ToArray();

        var hits = await semanticSearch.SearchAsync(
            queryVector, limit: 10, userId: Guid.NewGuid(), role: "Admin", familyMemberId: Guid.NewGuid(),
            minSimilarity: 0.0, ct: CancellationToken.None);

        hits.Should().Contain(h => h.EntityId == document.Id);
    }

    [Fact]
    public async Task FtsSearch_ChildNotAssignedToTask_DoesNotReturnIt()
    {
        var db = fixture.ResolveService<IFamilyOsDbContext>();
        var fts = fixture.ResolveService<ITaskDeadlineFtsSearchService>();

        var ownerMember = FamilyMember.Create("Szülő2", Relation.Self);
        var assigneeMember = FamilyMember.Create("Testvér2", Relation.Child);
        db.FamilyMembers.Add(ownerMember);
        db.FamilyMembers.Add(assigneeMember);

        var owner = UserAccount.Create(
            familyMemberId: ownerMember.Id,
            googleSubject: $"google_{Guid.NewGuid():N}",
            email: $"{Guid.NewGuid():N}@test.local",
            displayName: "Szülő2",
            role: UserRole.Adult);
        db.UserAccounts.Add(owner);
        await db.SaveChangesAsync(CancellationToken.None);

        var task = FamilyTask.Create(
            title: "Egyedi kulcsszó zubrovka123 feladat",
            createdByUserAccountId: owner.Id,
            assignedToFamilyMemberId: assigneeMember.Id,
            isPrivate: false);
        db.Tasks.Add(task);

        await db.SaveChangesAsync(CancellationToken.None);

        var childFamilyMemberId = Guid.NewGuid();
        var childHits = await fts.SearchTasksAsync(
            "zubrovka123", userId: Guid.NewGuid(), role: "Child", familyMemberId: childFamilyMemberId,
            limit: 10, suggestedOnly: false, ct: CancellationToken.None);
        childHits.Should().NotContain(h => h.EntityId == task.Id);

        var assigneeHits = await fts.SearchTasksAsync(
            "zubrovka123", userId: Guid.NewGuid(), role: "Child", familyMemberId: assigneeMember.Id,
            limit: 10, suggestedOnly: false, ct: CancellationToken.None);
        assigneeHits.Should().Contain(h => h.EntityId == task.Id);

        var adultHits = await fts.SearchTasksAsync(
            "zubrovka123", userId: Guid.NewGuid(), role: "Adult", familyMemberId: null,
            limit: 10, suggestedOnly: false, ct: CancellationToken.None);
        adultHits.Should().Contain(h => h.EntityId == task.Id);
    }
}
