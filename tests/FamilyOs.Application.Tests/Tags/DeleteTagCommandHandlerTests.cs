using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Common.Errors;
using FamilyOs.Application.Tags;
using FamilyOs.Application.Tests.Common;
using FamilyOs.Domain.Entities;
using NSubstitute;

namespace FamilyOs.Application.Tests.Tags;

/// <summary>
/// BUG-9 (docs/qa/bugs-2026-12-28.md, REQ-TAG-01) — DeleteTagCommandHandler used to throw
/// plain BCL exceptions (KeyNotFoundException/InvalidOperationException) that the
/// ExceptionToProblemDetailsMiddleware doesn't recognize, so every failure path fell through
/// to a misleading 500 "Belső hiba" instead of the specific 404/409.
/// </summary>
public sealed class DeleteTagCommandHandlerTests
{
    private sealed class Fixture
    {
        public IFamilyOsDbContext Db { get; } = Substitute.For<IFamilyOsDbContext>();

        public DeleteTagCommandHandler BuildHandler() => new(Db);

        public void SetTags(List<Tag> tags)
        {
            var set = MockDbSet.Create(tags);
            Db.Tags.Returns(set);
        }
    }

    [Fact]
    public async Task Handle_TagDoesNotExist_ThrowsNotFoundException()
    {
        var fx = new Fixture();
        fx.SetTags([]);
        var handler = fx.BuildHandler();

        await Assert.ThrowsAsync<NotFoundException>(() =>
            handler.Handle(new DeleteTagCommand(Guid.NewGuid(), Force: true), default));
    }

    [Fact]
    public async Task Handle_TagInUse_WithoutForce_ThrowsConflictException()
    {
        var tag = Tag.Create("suli");
        tag.IncrementUsage(); // UsageCount = 2
        var fx = new Fixture();
        fx.SetTags([tag]);
        var handler = fx.BuildHandler();

        await Assert.ThrowsAsync<ConflictException>(() =>
            handler.Handle(new DeleteTagCommand(tag.Id, Force: false), default));
    }

    [Fact]
    public async Task Handle_TagInUse_WithForce_RemovesTag()
    {
        var tag = Tag.Create("suli");
        tag.IncrementUsage();
        var fx = new Fixture();
        fx.SetTags([tag]);
        var handler = fx.BuildHandler();

        await handler.Handle(new DeleteTagCommand(tag.Id, Force: true), default);

        fx.Db.Tags.Received(1).Remove(tag);
        await fx.Db.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
