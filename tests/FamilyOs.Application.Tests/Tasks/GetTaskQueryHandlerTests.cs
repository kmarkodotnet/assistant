using FamilyOs.Application.Abstractions.Common;
using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Common.Errors;
using FamilyOs.Application.Tasks;
using FamilyOs.Application.Tests.Common;
using FamilyOs.Domain.Entities;
using NSubstitute;

namespace FamilyOs.Application.Tests.Tasks;

/// <summary>
/// BUG-7 (docs/qa/bugs-2026-12-28.md) — REQ-RBAC-03 kiterjesztése az egyedi GET-re:
/// a nem látható feladatra 404-et kell adni (NotFoundException), nem 403-at, hogy a
/// válasz ne szivárogtassa a rekord létezését.
/// </summary>
public sealed class GetTaskQueryHandlerTests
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
        db.Tasks.Returns(taskSet);
        return db;
    }

    [Fact]
    public async Task Handle_ChildCaller_TaskAssignedToOwnFamilyMember_ReturnsDto()
    {
        var childFamilyMemberId = Guid.NewGuid();
        var task = FamilyTask.Create("Mosogatás", Guid.NewGuid(), assignedToFamilyMemberId: childFamilyMemberId);

        var db = BuildDb(new List<FamilyTask> { task });

        var handler = new GetTaskQueryHandler(db, CurrentUser("Child", childFamilyMemberId));

        var result = await handler.Handle(new GetTaskQuery(task.Id, Guid.NewGuid()), default);

        result.Id.Should().Be(task.Id);
    }

    [Fact]
    public async Task Handle_ChildCaller_TaskAssignedToOtherFamilyMember_ThrowsNotFound_NotForbidden()
    {
        var task = FamilyTask.Create("Másik feladat", Guid.NewGuid(), assignedToFamilyMemberId: Guid.NewGuid());

        var db = BuildDb(new List<FamilyTask> { task });

        var handler = new GetTaskQueryHandler(db, CurrentUser("Child", Guid.NewGuid()));

        var act = async () => await handler.Handle(new GetTaskQuery(task.Id, Guid.NewGuid()), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Handle_ChildCaller_PrivateTaskAssignedToOwnFamilyMember_ThrowsNotFound()
    {
        var childFamilyMemberId = Guid.NewGuid();
        var task = FamilyTask.Create(
            "Titkos", Guid.NewGuid(), assignedToFamilyMemberId: childFamilyMemberId, isPrivate: true);

        var db = BuildDb(new List<FamilyTask> { task });

        var handler = new GetTaskQueryHandler(db, CurrentUser("Child", childFamilyMemberId));

        var act = async () => await handler.Handle(new GetTaskQuery(task.Id, Guid.NewGuid()), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Handle_AdultCaller_OtherUsersPrivateTask_ThrowsNotFound_NotForbidden()
    {
        var owner = Guid.NewGuid();
        var task = FamilyTask.Create("Titkos", owner, isPrivate: true);

        var db = BuildDb(new List<FamilyTask> { task });

        var handler = new GetTaskQueryHandler(db, CurrentUser("Adult"));

        var act = async () => await handler.Handle(new GetTaskQuery(task.Id, Guid.NewGuid()), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Handle_MissingTask_ThrowsNotFound()
    {
        var db = BuildDb(new List<FamilyTask>());

        var handler = new GetTaskQueryHandler(db, CurrentUser("Adult"));

        var act = async () => await handler.Handle(new GetTaskQuery(Guid.NewGuid(), Guid.NewGuid()), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }
}
