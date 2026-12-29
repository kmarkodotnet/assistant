using FamilyOs.Application.Abstractions.Common;
using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Dashboard;
using FamilyOs.Application.Tests.Common;
using FamilyOs.Domain.Entities;
using FamilyOs.Domain.Enums;
using NSubstitute;

namespace FamilyOs.Application.Tests.Dashboard;

/// <summary>
/// BUG-12 (docs/qa/bugs-2026-12-28.md) — REQ-DASH-02: a "lecsúszott" összesítő csak a
/// 14 napnál régebben lejárt, nyugtázatlan határidőket tartalmazza.
/// BUG-7 — REQ-RBAC-03: a dashboard-összesítők (upcoming/overdue/suggestions) Tasks/Deadlines
/// forrásai is a Child-szűrést alkalmazzák.
/// </summary>
public sealed class GetDashboardQueryHandlerTests
{
    private static ICurrentUserAccessor CurrentUser(string? role, Guid? familyMemberId = null)
    {
        var accessor = Substitute.For<ICurrentUserAccessor>();
        accessor.Role.Returns(role);
        accessor.FamilyMemberId.Returns(familyMemberId);
        return accessor;
    }

    private static IFamilyOsDbContext BuildDb(
        List<Deadline> deadlines, List<FamilyTask>? tasks = null, List<Document>? documents = null)
    {
        var deadlineSet = MockDbSet.Create(deadlines);
        var taskSet = MockDbSet.Create(tasks ?? new List<FamilyTask>());
        var documentSet = MockDbSet.Create(documents ?? new List<Document>());
        var savedSearchSet = MockDbSet.Create(new List<SavedSearch>());
        var documentTagSet = MockDbSet.Create(new List<DocumentTag>());
        var documentTopicSet = MockDbSet.Create(new List<DocumentTopic>());

        var db = Substitute.For<IFamilyOsDbContext>();
        db.Deadlines.Returns(deadlineSet);
        db.Tasks.Returns(taskSet);
        db.Documents.Returns(documentSet);
        db.SavedSearches.Returns(savedSearchSet);
        db.DocumentTags.Returns(documentTagSet);
        db.DocumentTopics.Returns(documentTopicSet);
        return db;
    }

    private static Deadline OverdueDeadlineAt(
        DateTime dueDateUtc, string title, Guid creator, Guid? relatedFamilyMemberId = null, bool isPrivate = false)
    {
        var d = Deadline.Create(title, dueDateUtc, creator, relatedFamilyMemberId: relatedFamilyMemberId, isPrivate: isPrivate);
        d.SetStatus(DeadlineStatus.Due);
        return d;
    }

    private static Deadline OverdueDeadline(int daysAgo, Guid creator, Guid? relatedFamilyMemberId = null, bool isPrivate = false)
        => OverdueDeadlineAt(DateTime.UtcNow.AddDays(-daysAgo), $"Lejárt {daysAgo} napja", creator, relatedFamilyMemberId, isPrivate);

    [Fact]
    public async Task Handle_Overdue_13DaysAgo_IsNotIncluded()
    {
        var creator = Guid.NewGuid();
        var deadline = OverdueDeadline(13, creator);

        var db = BuildDb(new List<Deadline> { deadline });
        var handler = new GetDashboardQueryHandler(db, CurrentUser("Adult"));

        var result = await handler.Handle(new GetDashboardQuery(creator), default);

        result.OverdueReminders.Should().NotContain(x => x.Id == deadline.Id);
    }

    [Fact]
    public async Task Handle_Overdue_JustUnder14DayThreshold_IsNotIncluded()
    {
        // REQ-DASH-02: "14 napnál régebben" — egy olyan határidő, ami még NEM régebbi
        // 14 napnál (itt: 14 nap mínusz 10 másodperc), a boundary másik oldalán marad ki.
        // Szándékosan nem pontosan "now - 14 nap"-ot használ, mert a handler saját
        // DateTime.UtcNow-ja néhány ms-mal később fut le, mint a teszt-fixture összeállítása —
        // egy pontos egyenlőségi határ emiatt flaky lenne.
        var creator = Guid.NewGuid();
        var deadline = OverdueDeadlineAt(
            DateTime.UtcNow.AddDays(-14).AddSeconds(10), "Lejárt majdnem 14 napja", creator);

        var db = BuildDb(new List<Deadline> { deadline });
        var handler = new GetDashboardQueryHandler(db, CurrentUser("Adult"));

        var result = await handler.Handle(new GetDashboardQuery(creator), default);

        result.OverdueReminders.Should().NotContain(x => x.Id == deadline.Id);
    }

    [Fact]
    public async Task Handle_Overdue_JustOver14DayThreshold_IsIncluded()
    {
        var creator = Guid.NewGuid();
        var deadline = OverdueDeadlineAt(
            DateTime.UtcNow.AddDays(-14).AddSeconds(-10), "Lejárt kicsit több mint 14 napja", creator);

        var db = BuildDb(new List<Deadline> { deadline });
        var handler = new GetDashboardQueryHandler(db, CurrentUser("Adult"));

        var result = await handler.Handle(new GetDashboardQuery(creator), default);

        result.OverdueReminders.Should().ContainSingle(x => x.Id == deadline.Id);
    }

    [Fact]
    public async Task Handle_Overdue_15DaysAgo_IsIncluded()
    {
        var creator = Guid.NewGuid();
        var deadline = OverdueDeadline(15, creator);

        var db = BuildDb(new List<Deadline> { deadline });
        var handler = new GetDashboardQueryHandler(db, CurrentUser("Adult"));

        var result = await handler.Handle(new GetDashboardQuery(creator), default);

        result.OverdueReminders.Should().ContainSingle(x => x.Id == deadline.Id);
    }

    [Fact]
    public async Task Handle_ChildCaller_OverdueWidget_OnlyShowsOwnRelatedDeadline()
    {
        var childFamilyMemberId = Guid.NewGuid();
        var creator = Guid.NewGuid();

        var related = OverdueDeadline(20, creator, relatedFamilyMemberId: childFamilyMemberId);
        var unrelated = OverdueDeadline(20, creator);

        var db = BuildDb(new List<Deadline> { related, unrelated });
        var handler = new GetDashboardQueryHandler(db, CurrentUser("Child", childFamilyMemberId));

        var result = await handler.Handle(new GetDashboardQuery(creator), default);

        result.OverdueReminders.Should().ContainSingle(x => x.Id == related.Id);
        result.OverdueReminders.Should().NotContain(x => x.Id == unrelated.Id);
    }

    [Fact]
    public async Task Handle_ChildCaller_UpcomingWidget_OnlyShowsOwnRelatedDeadline()
    {
        var childFamilyMemberId = Guid.NewGuid();
        var creator = Guid.NewGuid();

        var related = Deadline.Create(
            "Saját", DateTime.UtcNow.AddDays(2), creator, relatedFamilyMemberId: childFamilyMemberId);
        var unrelated = Deadline.Create("Idegen", DateTime.UtcNow.AddDays(2), creator);

        var db = BuildDb(new List<Deadline> { related, unrelated });
        var handler = new GetDashboardQueryHandler(db, CurrentUser("Child", childFamilyMemberId));

        var result = await handler.Handle(new GetDashboardQuery(creator), default);

        result.UpcomingDeadlines.Should().ContainSingle(x => x.Id == related.Id);
        result.UpcomingDeadlines.Should().NotContain(x => x.Id == unrelated.Id);
    }

    [Fact]
    public async Task Handle_ChildCaller_SuggestionsCount_OnlyCountsOwnRelatedTasks()
    {
        var childFamilyMemberId = Guid.NewGuid();
        var creator = Guid.NewGuid();

        var ownSuggestedTask = FamilyTask.CreateSuggestion(
            "Saját javaslat", Guid.NewGuid(), creator, assignedToFamilyMemberId: childFamilyMemberId);
        var otherSuggestedTask = FamilyTask.CreateSuggestion("Idegen javaslat", Guid.NewGuid(), creator);

        var db = BuildDb(
            new List<Deadline>(),
            new List<FamilyTask> { ownSuggestedTask, otherSuggestedTask });
        var handler = new GetDashboardQueryHandler(db, CurrentUser("Child", childFamilyMemberId));

        var result = await handler.Handle(new GetDashboardQuery(creator), default);

        result.PendingSuggestions.Tasks.Should().Be(1);
    }
}
