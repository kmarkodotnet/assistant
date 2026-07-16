using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Ai.ReadOnlyTools;
using FamilyOs.Application.Common.Authorization;
using FamilyOs.Application.Tests.Common;
using FamilyOs.Domain.Entities;
using NSubstitute;
using DomainTaskStatus = FamilyOs.Domain.Enums.TaskStatus;

namespace FamilyOs.Application.Tests.Ai.ReadOnlyTools;

public sealed class ListTasksToolTests
{
    private static readonly ToolExecutionContext Ctx =
        new(Guid.NewGuid(), Guid.NewGuid(), "Child", DateTime.UtcNow, "Europe/Budapest");

    private static JsonElement Args(string json = "{}") => JsonDocument.Parse(json).RootElement;

    [Fact]
    public async Task ExecuteAsync_FiltersOutTasksTheCallerCannotRead()
    {
        var visible = FamilyTask.Create("Bevásárlás", Guid.NewGuid());
        var hidden = FamilyTask.Create("Titkos feladat", Guid.NewGuid(), isPrivate: true);

        var db = Substitute.For<IFamilyOsDbContext>();
        var set = MockDbSet.Create(new List<FamilyTask> { visible, hidden });
        db.Tasks.Returns(set);

        var auth = Substitute.For<IFamilyOsAuthorizationService>();
        auth.CanReadTask(visible).Returns(true);
        auth.CanReadTask(hidden).Returns(false);

        var tool = new ListTasksTool(db, auth);

        var result = await tool.ExecuteAsync(Args(), Ctx, default);

        result.SourceIds.Should().ContainSingle().Which.Should().Be(visible.Id.ToString());
        result.ResultJson.Should().Contain("Bevásárlás");
        result.ResultJson.Should().NotContain("Titkos feladat");
    }

    [Fact]
    public async Task ExecuteAsync_ExcludesSuggestedTasksByDefault()
    {
        var open = FamilyTask.Create("Nyitott", Guid.NewGuid());
        var suggested = FamilyTask.CreateSuggestion("Javasolt", Guid.NewGuid(), Guid.NewGuid());

        var db = Substitute.For<IFamilyOsDbContext>();
        var set = MockDbSet.Create(new List<FamilyTask> { open, suggested });
        db.Tasks.Returns(set);

        var auth = Substitute.For<IFamilyOsAuthorizationService>();
        auth.CanReadTask(Arg.Any<FamilyTask>()).Returns(true);

        var tool = new ListTasksTool(db, auth);

        var result = await tool.ExecuteAsync(Args(), Ctx, default);

        result.ResultJson.Should().Contain("Nyitott");
        result.ResultJson.Should().NotContain("Javasolt");
    }

    [Fact]
    public async Task ExecuteAsync_StatusFilter_OnlyMatchingStatusReturned()
    {
        var open = FamilyTask.Create("Nyitott", Guid.NewGuid());
        var done = FamilyTask.Create("Kész", Guid.NewGuid());
        done.SetStatus(DomainTaskStatus.Done);

        var db = Substitute.For<IFamilyOsDbContext>();
        var set = MockDbSet.Create(new List<FamilyTask> { open, done });
        db.Tasks.Returns(set);

        var auth = Substitute.For<IFamilyOsAuthorizationService>();
        auth.CanReadTask(Arg.Any<FamilyTask>()).Returns(true);

        var tool = new ListTasksTool(db, auth);

        var result = await tool.ExecuteAsync(Args("""{"status":"Done"}"""), Ctx, default);

        result.ResultJson.Should().Contain("Kész");
        result.ResultJson.Should().NotContain("Nyitott");
    }
}
