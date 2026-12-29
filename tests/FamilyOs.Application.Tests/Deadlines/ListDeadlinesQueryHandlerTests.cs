using FamilyOs.Application.Abstractions.Common;
using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Deadlines;
using FamilyOs.Application.Tests.Common;
using FamilyOs.Domain.Entities;
using NSubstitute;

namespace FamilyOs.Application.Tests.Deadlines;

/// <summary>
/// BUG-7 (docs/qa/bugs-2026-12-28.md) — REQ-RBAC-03: Child csak a hozzá kötött, nem-privát
/// határidőket láthatja a listában, nem minden nem-privát határidőt.
/// </summary>
public sealed class ListDeadlinesQueryHandlerTests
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
    public async Task Handle_ChildCaller_OnlySeesOwnRelatedNonPrivateDeadline_NotUnrelated()
    {
        var childFamilyMemberId = Guid.NewGuid();
        var creator = Guid.NewGuid();

        var related = Deadline.Create(
            "Fogorvos", DateTime.UtcNow.AddDays(3), creator, relatedFamilyMemberId: childFamilyMemberId);
        var unrelated = Deadline.Create("Másik határidő", DateTime.UtcNow.AddDays(3), creator);

        var db = BuildDb(new List<Deadline> { related, unrelated });

        var handler = new ListDeadlinesQueryHandler(db, CurrentUser("Child", childFamilyMemberId));

        var result = await handler.Handle(
            new ListDeadlinesQuery(creator, null, null, null, null),
            default);

        result.Should().ContainSingle(d => d.Id == related.Id);
        result.Should().NotContain(d => d.Id == unrelated.Id);
    }

    [Fact]
    public async Task Handle_ChildCaller_PrivateDeadlineRelatedToChild_IsNotVisible()
    {
        var childFamilyMemberId = Guid.NewGuid();
        var creator = Guid.NewGuid();

        var privateRelated = Deadline.Create(
            "Titkos", DateTime.UtcNow.AddDays(3), creator, relatedFamilyMemberId: childFamilyMemberId, isPrivate: true);

        var db = BuildDb(new List<Deadline> { privateRelated });

        var handler = new ListDeadlinesQueryHandler(db, CurrentUser("Child", childFamilyMemberId));

        var result = await handler.Handle(
            new ListDeadlinesQuery(creator, null, null, null, null),
            default);

        result.Should().BeEmpty();
    }

    [Fact]
    public async Task Handle_ChildCaller_NoRelatedDeadlines_ReturnsEmptyList()
    {
        var creator = Guid.NewGuid();
        var foreign = Deadline.Create("Idegen határidő", DateTime.UtcNow.AddDays(3), creator, relatedFamilyMemberId: Guid.NewGuid());

        var db = BuildDb(new List<Deadline> { foreign });

        var handler = new ListDeadlinesQueryHandler(db, CurrentUser("Child", Guid.NewGuid()));

        var result = await handler.Handle(
            new ListDeadlinesQuery(creator, null, null, null, null),
            default);

        result.Should().BeEmpty();
    }

    [Fact]
    public async Task Handle_AdultCaller_KeepsExistingPrivateOnlyFilter_SeesUnrelatedNonPrivateDeadline()
    {
        var creator = Guid.NewGuid();
        var otherAdult = Guid.NewGuid();
        var unrelated = Deadline.Create("Másik felnőtt határideje", DateTime.UtcNow.AddDays(3), otherAdult);

        var db = BuildDb(new List<Deadline> { unrelated });

        var handler = new ListDeadlinesQueryHandler(db, CurrentUser("Adult"));

        var result = await handler.Handle(
            new ListDeadlinesQuery(creator, null, null, null, null),
            default);

        result.Should().ContainSingle(d => d.Id == unrelated.Id);
    }
}
