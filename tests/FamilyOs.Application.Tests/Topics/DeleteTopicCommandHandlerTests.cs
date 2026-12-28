using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Common.Errors;
using FamilyOs.Application.Tests.Common;
using FamilyOs.Application.Topics;
using FamilyOs.Domain.Entities;
using NSubstitute;

namespace FamilyOs.Application.Tests.Topics;

/// <summary>
/// BUG-9 (docs/qa/bugs-2026-12-28.md, REQ-TAG-02) — DeleteTopicCommandHandler used to throw
/// plain BCL exceptions (KeyNotFoundException/InvalidOperationException), falling through to a
/// misleading 500 instead of the specific 404 (not found) / 409 (has children, in use).
/// </summary>
public sealed class DeleteTopicCommandHandlerTests
{
    private sealed class Fixture
    {
        public IFamilyOsDbContext Db { get; } = Substitute.For<IFamilyOsDbContext>();

        public DeleteTopicCommandHandler BuildHandler() => new(Db);

        public void SetTopics(List<Topic> topics)
        {
            var set = MockDbSet.Create(topics);
            Db.Topics.Returns(set);
        }
    }

    [Fact]
    public async Task Handle_TopicDoesNotExist_ThrowsNotFoundException()
    {
        var fx = new Fixture();
        fx.SetTopics([]);
        var handler = fx.BuildHandler();

        await Assert.ThrowsAsync<NotFoundException>(() =>
            handler.Handle(new DeleteTopicCommand(Guid.NewGuid()), default));
    }

    [Fact]
    public async Task Handle_TopicHasChildren_ThrowsConflictException()
    {
        var parent = Topic.Create("Egészség", "egeszseg");
        var child = Topic.Create("Fogorvos", "fogorvos", parentId: parent.Id);
        parent.Children.Add(child);

        var fx = new Fixture();
        fx.SetTopics([parent, child]);
        var handler = fx.BuildHandler();

        await Assert.ThrowsAsync<ConflictException>(() =>
            handler.Handle(new DeleteTopicCommand(parent.Id), default));
    }

    [Fact]
    public async Task Handle_TopicWithoutChildren_RemovesTopic()
    {
        var topic = Topic.Create("Egészség", "egeszseg");
        var fx = new Fixture();
        fx.SetTopics([topic]);
        var handler = fx.BuildHandler();

        await handler.Handle(new DeleteTopicCommand(topic.Id), default);

        fx.Db.Topics.Received(1).Remove(topic);
        await fx.Db.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
