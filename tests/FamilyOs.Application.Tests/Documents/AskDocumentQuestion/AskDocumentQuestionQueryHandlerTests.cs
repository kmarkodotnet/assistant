using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Common.Abstractions;
using FamilyOs.Application.Common.Authorization;
using FamilyOs.Application.Common.Errors;
using FamilyOs.Application.Documents.AskDocumentQuestion;
using FamilyOs.Application.Search.Dtos;
using FamilyOs.Application.Tests.Common;
using FamilyOs.Domain.Entities;
using FamilyOs.Domain.Enums;
using NSubstitute;
using Pgvector;

namespace FamilyOs.Application.Tests.Documents.AskDocumentQuestion;

public sealed class AskDocumentQuestionQueryHandlerTests
{
    private static Document CreateDocument() =>
        Document.Create("Biztosítási kötvény", "file.pdf", "application/pdf", 100, "/tmp/x", "sha",
            SourceType.Upload, Origin.Manual, Guid.NewGuid());

    private static DocumentChunk CreateChunk(Guid documentId, int index, string content) =>
        DocumentChunk.Create(documentId, index, content);

    private sealed class Fixture
    {
        public IFamilyOsDbContext Db { get; } = Substitute.For<IFamilyOsDbContext>();
        public IFamilyOsAuthorizationService Auth { get; } = Substitute.For<IFamilyOsAuthorizationService>();
        public IQuestionAnswerService QaService { get; } = Substitute.For<IQuestionAnswerService>();
        public IQuestionCondenser Condenser { get; } = Substitute.For<IQuestionCondenser>();
        public IQueryEmbeddingCache EmbeddingCache { get; } = Substitute.For<IQueryEmbeddingCache>();
        public IEmbedder Embedder { get; } = Substitute.For<IEmbedder>();
        public IAuditLogger AuditLogger { get; } = Substitute.For<IAuditLogger>();

        public AskDocumentQuestionQueryHandler BuildHandler() =>
            new(Db, Auth, QaService, Condenser, EmbeddingCache, Embedder, AuditLogger);

        public void SetDocuments(List<Document> documents)
        {
            var set = MockDbSet.Create(documents);
            Db.Documents.Returns(set);
        }

        public void SetChunks(List<DocumentChunk> chunks)
        {
            var set = MockDbSet.Create(chunks);
            Db.DocumentChunks.Returns(set);
        }
    }

    [Fact]
    public async Task Handle_DocumentNotFound_ThrowsNotFoundException()
    {
        var fx = new Fixture();
        fx.SetDocuments([]);
        fx.SetChunks([]);
        var handler = fx.BuildHandler();

        await Assert.ThrowsAsync<NotFoundException>(() =>
            handler.Handle(new AskDocumentQuestionQuery(Guid.NewGuid(), "Mennyi az önrész?", null), default));
    }

    [Fact]
    public async Task Handle_NotReadable_ThrowsForbiddenException()
    {
        var doc = CreateDocument();
        var fx = new Fixture();
        fx.SetDocuments([doc]);
        fx.SetChunks([]);
        fx.Auth.CanReadDocument(Arg.Any<Document>()).Returns(false);
        var handler = fx.BuildHandler();

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            handler.Handle(new AskDocumentQuestionQuery(doc.Id, "Mennyi az önrész?", null), default));
    }

    [Fact]
    public async Task Handle_NoChunks_ReturnsNoDataAnswerWithoutCallingQaService()
    {
        var doc = CreateDocument();
        var fx = new Fixture();
        fx.SetDocuments([doc]);
        fx.SetChunks([]);
        fx.Auth.CanReadDocument(Arg.Any<Document>()).Returns(true);
        var handler = fx.BuildHandler();

        var result = await handler.Handle(new AskDocumentQuestionQuery(doc.Id, "Mennyi az önrész?", null), default);

        result.Answer.Should().Contain("nincs kinyert szöveg");
        result.Confidence.Should().Be(0.0);
        await fx.QaService.DidNotReceive().AnswerAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<(string, string)>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_HappyPath_ReturnsGuardValidatedAnswer()
    {
        var doc = CreateDocument();
        var chunk = CreateChunk(doc.Id, 0, "Az önrész 50000 forint.");
        var fx = new Fixture();
        fx.SetDocuments([doc]);
        fx.SetChunks([chunk]);
        fx.Auth.CanReadDocument(Arg.Any<Document>()).Returns(true);
        fx.QaService.AnswerAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<(string chunkId, string content)>>(), Arg.Any<CancellationToken>())
            .Returns(new AnswerResult("Az önrész 50000 forint.", [chunk.Id.ToString()], 0.9));
        var handler = fx.BuildHandler();

        var result = await handler.Handle(new AskDocumentQuestionQuery(doc.Id, "Mennyi az önrész?", null), default);

        result.Answer.Should().Be("Az önrész 50000 forint.");
        result.AnswerSources.Should().Contain(chunk.Id.ToString());
        result.Confidence.Should().Be(0.9);
    }

    [Fact]
    public async Task Handle_CitesUnretrievedChunk_HallucinationGuardFallsBack()
    {
        var doc = CreateDocument();
        var chunk = CreateChunk(doc.Id, 0, "Az önrész 50000 forint.");
        var fx = new Fixture();
        fx.SetDocuments([doc]);
        fx.SetChunks([chunk]);
        fx.Auth.CanReadDocument(Arg.Any<Document>()).Returns(true);
        fx.QaService.AnswerAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<(string chunkId, string content)>>(), Arg.Any<CancellationToken>())
            .Returns(new AnswerResult("Az önrész 50000 forint.", ["chunk-not-retrieved"], 0.9));
        var handler = fx.BuildHandler();

        var result = await handler.Handle(new AskDocumentQuestionQuery(doc.Id, "Mennyi az önrész?", null), default);

        result.Confidence.Should().Be(0.0);
        result.AnswerSources.Should().BeEmpty();
    }

    [Fact]
    public async Task Handle_ShortFollowUpWithConversation_CondensesBeforeRetrieval()
    {
        var doc = CreateDocument();
        var chunk = CreateChunk(doc.Id, 0, "A garancia 2027-03-01-ig érvényes.");
        var fx = new Fixture();
        fx.SetDocuments([doc]);
        fx.SetChunks([chunk]);
        fx.Auth.CanReadDocument(Arg.Any<Document>()).Returns(true);
        fx.Condenser.CondenseAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<ConversationTurn>>(), Arg.Any<CancellationToken>())
            .Returns("Mikor jár le a garancia?");
        fx.QaService.AnswerAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<(string chunkId, string content)>>(), Arg.Any<CancellationToken>())
            .Returns(new AnswerResult("2027-03-01-ig.", [chunk.Id.ToString()], 0.9));
        var handler = fx.BuildHandler();

        var conversation = new[] { new ConversationTurn("Mennyi az önrész?", "50000 forint.", []) };
        await handler.Handle(new AskDocumentQuestionQuery(doc.Id, "Meddig?", conversation), default);

        await fx.Condenser.Received(1).CondenseAsync("Meddig?", Arg.Any<IReadOnlyList<ConversationTurn>>(), Arg.Any<CancellationToken>());
        await fx.QaService.Received(1).AnswerAsync("Mikor jár le a garancia?", Arg.Any<IReadOnlyList<(string chunkId, string content)>>(), Arg.Any<CancellationToken>());
    }

    private static readonly float[] AlignedVector = [1f, 0f, 0f];
    private static readonly float[] OrthogonalVector = [0f, 1f, 0f];

    [Fact]
    public async Task Handle_MoreThanMaxChunks_RanksByCosineSimilarityAndDropsTheOutlier()
    {
        var doc = CreateDocument();
        const string modelName = "test-model";
        const string outlierContent = "TOTALLY UNRELATED CONTENT";

        var relevantChunks = Enumerable.Range(0, 20)
            .Select(i => CreateChunk(doc.Id, i, $"relevant-{i}"))
            .ToList();
        foreach (var c in relevantChunks)
            c.SetEmbedding(new Vector(AlignedVector), modelName);

        var outlier = CreateChunk(doc.Id, 20, outlierContent);
        outlier.SetEmbedding(new Vector(OrthogonalVector), modelName); // orthogonal — cosine similarity 0

        var allChunks = relevantChunks.Append(outlier).ToList(); // 21 total, MaxChunks = 20

        var fx = new Fixture();
        fx.SetDocuments([doc]);
        fx.SetChunks(allChunks);
        fx.Auth.CanReadDocument(Arg.Any<Document>()).Returns(true);
        fx.Embedder.ModelName.Returns(modelName);
        fx.EmbeddingCache.GetOrComputeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(AlignedVector); // matches the "relevant" chunks exactly
        fx.QaService.AnswerAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<(string chunkId, string content)>>(), Arg.Any<CancellationToken>())
            .Returns(new AnswerResult("valasz", [], 0.5));
        var handler = fx.BuildHandler();

        await handler.Handle(new AskDocumentQuestionQuery(doc.Id, "kérdés", null), default);

        await fx.QaService.Received(1).AnswerAsync(
            Arg.Any<string>(),
            Arg.Is<IReadOnlyList<(string chunkId, string content)>>(sources =>
                sources.Count == 20 && sources.All(s => s.content != outlierContent)),
            Arg.Any<CancellationToken>());
    }
}
