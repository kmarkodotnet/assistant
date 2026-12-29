using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Common.Authorization;
using FamilyOs.Application.Common.Errors;
using FamilyOs.Application.Documents.RemoveDocumentTag;
using FamilyOs.Application.Tests.Common;
using FamilyOs.Domain.Entities;
using FamilyOs.Domain.Enums;
using NSubstitute;

namespace FamilyOs.Application.Tests.Documents.RemoveDocumentTag;

/// <summary>
/// BUG-9 (docs/qa/bugs-2026-12-28.md, REQ-DOC-06) — DELETE /documents/{id}/tags/{tagId} used to
/// be a 501 stub. This covers the real handler that replaces it, 1:1 mirroring
/// RemoveDocumentTopicCommandHandler's already-correct behavior.
/// </summary>
public sealed class RemoveDocumentTagCommandHandlerTests
{
    private static Document CreateDocument() =>
        Document.Create("Biztosítási kötvény", "file.pdf", "application/pdf", 100, "/tmp/x", "sha",
            SourceType.Upload, Origin.Manual, Guid.NewGuid());

    private sealed class Fixture
    {
        public IFamilyOsDbContext Db { get; } = Substitute.For<IFamilyOsDbContext>();
        public IFamilyOsAuthorizationService Auth { get; } = Substitute.For<IFamilyOsAuthorizationService>();

        public RemoveDocumentTagCommandHandler BuildHandler() => new(Db, Auth);

        public void SetDocuments(List<Document> documents)
        {
            var set = MockDbSet.Create(documents);
            Db.Documents.Returns(set);
        }

        public void SetDocumentTags(List<Domain.Entities.DocumentTag> links)
        {
            var set = MockDbSet.Create(links);
            Db.DocumentTags.Returns(set);
        }
    }

    [Fact]
    public async Task Handle_DocumentNotFound_ThrowsNotFoundException()
    {
        var fx = new Fixture();
        fx.SetDocuments([]);
        fx.SetDocumentTags([]);
        var handler = fx.BuildHandler();

        await Assert.ThrowsAsync<NotFoundException>(() =>
            handler.Handle(new RemoveDocumentTagCommand(Guid.NewGuid(), Guid.NewGuid()), default));
    }

    [Fact]
    public async Task Handle_NoWriteAccess_ThrowsForbiddenException()
    {
        var doc = CreateDocument();
        var fx = new Fixture();
        fx.SetDocuments([doc]);
        fx.SetDocumentTags([]);
        fx.Auth.CanWriteDocument(doc).Returns(false);
        var handler = fx.BuildHandler();

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            handler.Handle(new RemoveDocumentTagCommand(doc.Id, Guid.NewGuid()), default));
    }

    [Fact]
    public async Task Handle_LinkExists_RemovesIt()
    {
        var doc = CreateDocument();
        var tagId = Guid.NewGuid();
        var link = new Domain.Entities.DocumentTag { DocumentId = doc.Id, TagId = tagId };
        var fx = new Fixture();
        fx.SetDocuments([doc]);
        fx.SetDocumentTags([link]);
        fx.Auth.CanWriteDocument(doc).Returns(true);
        var handler = fx.BuildHandler();

        await handler.Handle(new RemoveDocumentTagCommand(doc.Id, tagId), default);

        fx.Db.DocumentTags.Received(1).Remove(link);
        await fx.Db.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_LinkDoesNotExist_NoOp()
    {
        var doc = CreateDocument();
        var fx = new Fixture();
        fx.SetDocuments([doc]);
        fx.SetDocumentTags([]);
        fx.Auth.CanWriteDocument(doc).Returns(true);
        var handler = fx.BuildHandler();

        await handler.Handle(new RemoveDocumentTagCommand(doc.Id, Guid.NewGuid()), default);

        await fx.Db.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
