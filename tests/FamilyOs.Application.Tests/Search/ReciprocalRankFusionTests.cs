using FamilyOs.Application.Search.Rrf;

namespace FamilyOs.Application.Tests.Search;

public sealed class ReciprocalRankFusionTests
{
    [Fact]
    public void Fuse_BothLists_ProducesCorrectRanking()
    {
        var id1 = Guid.NewGuid();
        var id2 = Guid.NewGuid();
        var id3 = Guid.NewGuid();

        // id1 appears in both lists at top positions → should win
        var fts = new List<Guid> { id1, id2 };
        var vector = new List<Guid> { id1, id3 };

        var result = ReciprocalRankFusion.Fuse(fts, vector);

        Assert.NotEmpty(result);
        Assert.Equal(id1, result[0].id); // id1 appears in both, gets highest combined score
    }

    [Fact]
    public void Fuse_EmptyLists_ReturnsEmpty()
    {
        var result = ReciprocalRankFusion.Fuse([], []);
        Assert.Empty(result);
    }

    [Fact]
    public void Fuse_SingleListOnly_ReturnsItems()
    {
        var id1 = Guid.NewGuid();
        var id2 = Guid.NewGuid();

        var result = ReciprocalRankFusion.Fuse([id1, id2], []);
        Assert.Equal(2, result.Count);
    }

    // 07-llm-melyebb-integracio B2 — N-way overload (multi-query expansion feeds one
    // vector-ranked list per query variant into the same formula).

    [Fact]
    public void Fuse_NWayOverload_WithExactlyTwoLists_MatchesTwoArgOverload()
    {
        var id1 = Guid.NewGuid();
        var id2 = Guid.NewGuid();
        var id3 = Guid.NewGuid();
        var fts = new List<Guid> { id1, id2 };
        var vector = new List<Guid> { id1, id3 };

        var twoArg = ReciprocalRankFusion.Fuse(fts, vector);
        var nWay = ReciprocalRankFusion.Fuse([fts, vector]);

        Assert.Equal(twoArg, nWay);
    }

    [Fact]
    public void Fuse_NWayOverload_ItemInAllThreeLists_OutranksItemInOnlyOne()
    {
        var winner = Guid.NewGuid();
        var loner = Guid.NewGuid();

        var lists = new List<IReadOnlyList<Guid>>
        {
            new List<Guid> { winner, loner },
            new List<Guid> { winner },
            new List<Guid> { winner },
        };

        var result = ReciprocalRankFusion.Fuse(lists);

        Assert.Equal(winner, result[0].id);
        Assert.True(result[0].score > result.First(r => r.id == loner).score);
    }

    [Fact]
    public void Fuse_NWayOverload_EmptyListCollection_ReturnsEmpty()
    {
        var result = ReciprocalRankFusion.Fuse([]);
        Assert.Empty(result);
    }
}
