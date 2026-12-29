using FamilyOs.Application.Abstractions.Common;
using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Common.Errors;
using FamilyOs.Application.Deadlines;
using FamilyOs.Application.Tests.Common;
using FamilyOs.Domain.Entities;
using NSubstitute;

namespace FamilyOs.Application.Tests.Deadlines;

/// <summary>
/// BUG-7 (docs/qa/bugs-2026-12-28.md) — REQ-RBAC-03 kiterjesztése az egyedi GET-re:
/// a nem látható határidőre 404-et kell adni (NotFoundException), nem 403-at, hogy a
/// válasz ne szivárogtassa a rekord létezését.
/// </summary>
public sealed class GetDeadlineQueryHandlerTests
{
    private static ICurrentUserAccessor CurrentUser(string? role, Guid? familyMemberId = null)
    {
        var accessor = Substitute.For<ICurrentUserAccessor>();
        accessor.Role.Returns(role);
        accessor.FamilyMemberId.Returns(familyMemberId);
        return accessor;
    }

    private static IFamilyOsDbContext BuildDb(List<Deadline> deadlines)
    {{
        var db = Substitute.For<IFamilyOsDbContext>();
        var deadlineSet = MockDbSet.Create(deadlines);
        db.Deadlines.Returns(deadlineSet);
        return db;
    }}

    [Fact]
    public async Task Handle_ChildCaller_DeadlineRelatedToOwnFamilyMember_ReturnsDto()
    {
        var childFamilyMemberId = Guid.NewGuid();
        var deadline = Deadline.Create(
            "Fogorvos", DateTime.UtcNow.AddDays(3), Guid.NewGuid(), relatedFamilyMemberId: childFamilyMemberId);

        var db = BuildDb(new List<Deadline> { deadline });

        var handler = new GetDeadlineQueryHandler(db, CurrentUser("Child", childFamilyMemberId));

        var result = await handler.Handle(new GetDeadlineQuery(deadline.Id, Guid.NewGuid()), default);

        result.Id.Should().Be(deadline.Id);
    }

    [Fact]
    public async Task Handle_ChildCaller_DeadlineRelatedToOtherFamilyMember_ThrowsNotFound_NotForbidden()
    {
        var deadline = Deadline.Create(
            "Másik határidő", DateTime.UtcNow.AddDays(3), Guid.NewGuid(), relatedFamilyMemberId: Guid.NewGuid());

        var db = BuildDb(new List<Deadline> { deadline });

        var handler = new GetDeadlineQueryHandler(db, CurrentUser("Child", Guid.NewGuid()));

        var act = async () => await handler.Handle(new GetDeadlineQuery(deadline.Id, Guid.NewGuid()), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Handle_AdultCaller_OtherUsersPrivateDeadline_ThrowsNotFound_NotForbidden()
    {
        var owner = Guid.NewGuid();
        var deadline = Deadline.Create("Titkos", DateTime.UtcNow.AddDays(3), owner, isPrivate: true);

        var db = BuildDb(new List<Deadline> { deadline });

        var handler = new GetDeadlineQueryHandler(db, CurrentUser("Adult"));

        var act = async () => await handler.Handle(new GetDeadlineQuery(deadline.Id, Guid.NewGuid()), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Handle_MissingDeadline_ThrowsNotFound()
    {
        var db = BuildDb(new List<Deadline>());

        var handler = new GetDeadlineQueryHandler(db, CurrentUser("Adult"));

        var act = async () => await handler.Handle(new GetDeadlineQuery(Guid.NewGuid(), Guid.NewGuid()), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }
}
