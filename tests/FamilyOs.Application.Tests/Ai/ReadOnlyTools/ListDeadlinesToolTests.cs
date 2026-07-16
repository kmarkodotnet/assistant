using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Ai.ReadOnlyTools;
using FamilyOs.Application.Common.Authorization;
using FamilyOs.Application.Tests.Common;
using FamilyOs.Domain.Entities;
using FamilyOs.Domain.Enums;
using NSubstitute;

namespace FamilyOs.Application.Tests.Ai.ReadOnlyTools;

public sealed class ListDeadlinesToolTests
{
    private static readonly ToolExecutionContext Ctx =
        new(Guid.NewGuid(), Guid.NewGuid(), "Child", DateTime.UtcNow, "Europe/Budapest");

    private static JsonElement Args(string json = "{}") => JsonDocument.Parse(json).RootElement;

    [Fact]
    public async Task ExecuteAsync_FiltersOutDeadlinesTheCallerCannotRead()
    {
        // Simulates the Child-role restriction (FamilyOsAuthorizationService.CanReadDeadline):
        // only "visible" is readable by this caller, "hidden" (another family member's private
        // deadline) is not — the MUST invariant this card cares about most.
        var visible = Deadline.Create("Fogorvos", DateTime.UtcNow.AddDays(3), Guid.NewGuid());
        var hidden = Deadline.Create("Titkos", DateTime.UtcNow.AddDays(4), Guid.NewGuid(), isPrivate: true);

        var db = Substitute.For<IFamilyOsDbContext>();
        var set = MockDbSet.Create(new List<Deadline> { visible, hidden });
        db.Deadlines.Returns(set);

        var auth = Substitute.For<IFamilyOsAuthorizationService>();
        auth.CanReadDeadline(visible).Returns(true);
        auth.CanReadDeadline(hidden).Returns(false);

        var tool = new ListDeadlinesTool(db, auth);

        var result = await tool.ExecuteAsync(Args(), Ctx, default);

        result.Ok.Should().BeTrue();
        result.SourceIds.Should().ContainSingle().Which.Should().Be(visible.Id.ToString());
        result.ResultJson.Should().Contain("Fogorvos");
        result.ResultJson.Should().NotContain("Titkos");
    }

    [Fact]
    public async Task ExecuteAsync_DateRangeFilter_ExcludesOutOfRangeDeadlines()
    {
        var inRange = Deadline.Create("Belül", new DateTime(2026, 6, 15, 0, 0, 0, DateTimeKind.Utc), Guid.NewGuid());
        var outOfRange = Deadline.Create("Kívül", new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc), Guid.NewGuid());

        var db = Substitute.For<IFamilyOsDbContext>();
        var set = MockDbSet.Create(new List<Deadline> { inRange, outOfRange });
        db.Deadlines.Returns(set);

        var auth = Substitute.For<IFamilyOsAuthorizationService>();
        auth.CanReadDeadline(Arg.Any<Deadline>()).Returns(true);

        var tool = new ListDeadlinesTool(db, auth);

        var result = await tool.ExecuteAsync(Args("""{"from":"2026-01-01","to":"2026-12-31"}"""), Ctx, default);

        result.ResultJson.Should().Contain("Belül");
        result.ResultJson.Should().NotContain("Kívül");
    }

    [Fact]
    public async Task ExecuteAsync_UnresolvableFamilyMemberRef_SilentlyIgnoresFilterInsteadOfFailing()
    {
        var deadline = Deadline.Create("Fogorvos", DateTime.UtcNow.AddDays(3), Guid.NewGuid());

        var db = Substitute.For<IFamilyOsDbContext>();
        var deadlineSet = MockDbSet.Create(new List<Deadline> { deadline });
        var memberSet = MockDbSet.Create(new List<FamilyMember>());
        db.Deadlines.Returns(deadlineSet);
        db.FamilyMembers.Returns(memberSet);

        var auth = Substitute.For<IFamilyOsAuthorizationService>();
        auth.CanReadDeadline(Arg.Any<Deadline>()).Returns(true);

        var tool = new ListDeadlinesTool(db, auth);

        var result = await tool.ExecuteAsync(Args("""{"familyMemberRef":"Ismeretlen Névtelen"}"""), Ctx, default);

        result.Ok.Should().BeTrue();
        result.ResultJson.Should().Contain("Fogorvos"); // not dropped just because the name didn't resolve
    }
}
