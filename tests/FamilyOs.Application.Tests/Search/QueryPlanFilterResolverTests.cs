using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Ai;
using FamilyOs.Application.Search.Dtos;
using FamilyOs.Application.Search.Handlers;
using FamilyOs.Application.Tests.Common;
using FamilyOs.Domain.Entities;
using FamilyOs.Domain.Enums;
using NSubstitute;

namespace FamilyOs.Application.Tests.Search;

public sealed class QueryPlanFilterResolverTests
{
    private static IFamilyOsDbContext BuildDb(List<Topic> topics, List<FamilyMember> members)
    {
        var db = Substitute.For<IFamilyOsDbContext>();
        var topicSet = MockDbSet.Create(topics);
        var memberSet = MockDbSet.Create(members);
        db.Topics.Returns(topicSet);
        db.FamilyMembers.Returns(memberSet);
        return db;
    }

    [Fact]
    public async Task ApplyAsync_ResolvesTopicNameToSlug()
    {
        var topic = Topic.Create("Jármű", "jarmu");
        var db = BuildDb([topic], []);
        var resolver = new QueryPlanFilterResolver(db);
        var req = new SearchRequest { Query = "x" };

        var result = await resolver.ApplyAsync(req, new QueryPlanFilters(["Jármű"], null, null, null), default);

        Assert.Equal(["jarmu"], result.TopicSlugs!);
    }

    [Fact]
    public async Task ApplyAsync_UnresolvableTopicName_DropsSilentlyKeepsOriginalTopicSlugs()
    {
        var db = BuildDb([Topic.Create("Egészség", "egeszseg")], []);
        var resolver = new QueryPlanFilterResolver(db);
        var req = new SearchRequest { Query = "x", TopicSlugs = ["kezdeti-slug"] };

        var result = await resolver.ApplyAsync(req, new QueryPlanFilters(["Ismeretlen téma"], null, null, null), default);

        Assert.Equal(["kezdeti-slug"], result.TopicSlugs!);
    }

    [Fact]
    public async Task ApplyAsync_ResolvesFamilyMemberDisplayName()
    {
        var member = FamilyMember.Create("Peti", Relation.Child);
        var db = BuildDb([], [member]);
        var resolver = new QueryPlanFilterResolver(db);
        var req = new SearchRequest { Query = "x" };

        var result = await resolver.ApplyAsync(req, new QueryPlanFilters(null, "Peti", null, null), default);

        Assert.Equal(member.Id, result.RelatedFamilyMemberId);
    }

    [Fact]
    public async Task ApplyAsync_AmbiguousFamilyMemberName_LeavesOriginalUnset()
    {
        var m1 = FamilyMember.Create("Kis Kata", Relation.Child);
        var m2 = FamilyMember.Create("Nagy Kata", Relation.Spouse);
        var db = BuildDb([], [m1, m2]);
        var resolver = new QueryPlanFilterResolver(db);
        var req = new SearchRequest { Query = "x" };

        var result = await resolver.ApplyAsync(req, new QueryPlanFilters(null, "Kata", null, null), default);

        Assert.Null(result.RelatedFamilyMemberId);
    }

    [Fact]
    public async Task ApplyAsync_DateRange_AppliesFromAndTo()
    {
        var db = BuildDb([], []);
        var resolver = new QueryPlanFilterResolver(db);
        var req = new SearchRequest { Query = "x" };

        var result = await resolver.ApplyAsync(
            req, new QueryPlanFilters(null, null, new QueryPlanDateRange(new DateOnly(2026, 1, 1), new DateOnly(2026, 6, 30)), null), default);

        Assert.Equal(new DateOnly(2026, 1, 1), result.From);
        Assert.Equal(new DateOnly(2026, 6, 30), result.To);
    }

    [Fact]
    public async Task ApplyAsync_PreservesOtherRequestFields()
    {
        var db = BuildDb([], []);
        var resolver = new QueryPlanFilterResolver(db);
        var req = new SearchRequest { Query = "x", Page = 3, PageSize = 50, RequestId = "req-1" };

        var result = await resolver.ApplyAsync(req, new QueryPlanFilters(null, null, null, null), default);

        Assert.Equal("x", result.Query);
        Assert.Equal(3, result.Page);
        Assert.Equal(50, result.PageSize);
        Assert.Equal("req-1", result.RequestId);
    }
}
