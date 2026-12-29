using FamilyOs.Application.Abstractions.Common;
using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Tasks;
using FamilyOs.Application.Tests.Common;
using FamilyOs.Domain.Entities;
using NSubstitute;

namespace FamilyOs.Application.Tests.Tasks;

/// <summary>
/// BUG-7 (docs/qa/bugs-2026-12-28.md) — REQ-RBAC-03: Child csak a hozzá kötött, nem-privát
/// feladatokat láthatja a listában, nem minden nem-privát feladatot.
/// </summary>
public sealed class ListTasksQueryHandlerTests
{
    private static ICurrentUserAccessor CurrentUser(string? role, Guid? familyMemberId = null)
    {
        var accessor = Substitute.For<ICurrentUserAccessor>();
        accessor.Role.Returns(role);
        accessor.FamilyMemberId.Returns(familyMemberId);
        return accessor;
    }

    private static IFamilyOsDbContext BuildDb(List<FamilyTask> tasks)
    {
        var db = Substitute.For<IFamilyOsDbContext>();
        var taskSet = MockDbSet.Create(tasks);
        var summarySet = MockDbSet.Create(new List<DocumentSummary>());
        db.Tasks.Returns(taskSet);
        db.DocumentSummaries.Returns(summarySet);
        return db;
    }

    [Fact]
    public async Task Handle_ChildCaller_OnlySeesOwnUnrelatedNonPrivateTask_NotOthers()
    {
        var childFamilyMemberId = Guid.NewGuid();
        var creator = Guid.NewGuid();

        var assignedToChild = FamilyTask.Create("Mosogatás", creator, assignedToFamilyMemberId: childFamilyMemberId);
        var unrelated = FamilyTask.Create("Másik feladat", creator); // nincs senkihez rendelve

        var db = BuildDb(new List<FamilyTask> { assignedToChild, unrelated });
        var handler = new ListTasksQueryHandler(db, CurrentUser("Child", childFamilyMemberId));

        var result = await handler.Handle(
            new ListTasksQuery(creator, null, null, null, null),
            default);

        result.Should().ContainSingle(t => t.Id == assignedToChild.Id);
        result.Should().NotContain(t => t.Id == unrelated.Id);
    }

    [Fact]
    public async Task Handle_ChildCaller_PrivateTaskAssignedToChild_IsNotVisible()
    {
        var childFamilyMemberId = Guid.NewGuid();
        var creator = Guid.NewGuid();

        var privateAssigned = FamilyTask.Create(
            "Titkos", creator, assignedToFamilyMemberId: childFamilyMemberId, isPrivate: true);

        var db = BuildDb(new List<FamilyTask> { privateAssigned });
        var handler = new ListTasksQueryHandler(db, CurrentUser("Child", childFamilyMemberId));

        var result = await handler.Handle(
            new ListTasksQuery(creator, null, null, null, null),
            default);

        result.Should().BeEmpty();
    }

    [Fact]
    public async Task Handle_ChildCaller_NoRelatedTasks_ReturnsEmptyList()
    {
        var childFamilyMemberId = Guid.NewGuid();
        var creator = Guid.NewGuid();

        var foreignTask = FamilyTask.Create("Idegen feladat", creator, assignedToFamilyMemberId: Guid.NewGuid());

        var db = BuildDb(new List<FamilyTask> { foreignTask });
        var handler = new ListTasksQueryHandler(db, CurrentUser("Child", childFamilyMemberId));

        var result = await handler.Handle(
            new ListTasksQuery(creator, null, null, null, null),
            default);

        result.Should().BeEmpty();
    }

    [Fact]
    public async Task Handle_AdultCaller_KeepsExistingPrivateOnlyFilter_SeesUnrelatedNonPrivateTask()
    {
        var creator = Guid.NewGuid();
        var otherAdult = Guid.NewGuid();
        var unrelated = FamilyTask.Create("Másik felnőtt feladata", otherAdult);

        var db = BuildDb(new List<FamilyTask> { unrelated });
        var handler = new ListTasksQueryHandler(db, CurrentUser("Adult"));

        var result = await handler.Handle(
            new ListTasksQuery(creator, null, null, null, null),
            default);

        result.Should().ContainSingle(t => t.Id == unrelated.Id);
    }
}
