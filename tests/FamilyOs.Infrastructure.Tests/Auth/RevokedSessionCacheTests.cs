using FamilyOs.Infrastructure.Auth;
using FluentAssertions;
using Microsoft.Extensions.Caching.Memory;

namespace FamilyOs.Infrastructure.Tests.Auth;

public sealed class RevokedSessionCacheTests
{
    [Fact]
    public void Invalidate_RemovesTheCachedEntry_ForThatJti()
    {
        // Arrange — simulate RevokedSessionChecker having already cached "not revoked" for
        // this jti (same cache-key convention it uses internally).
        using var cache = new MemoryCache(new MemoryCacheOptions());
        const string jti = "some-jti";
        cache.Set(RevokedSessionCacheKeyFor(jti), false);

        var sut = new RevokedSessionCache(cache);

        // Act
        sut.Invalidate(jti);

        // Assert — the entry is gone, so the next read is a cache miss (forces a fresh DB check)
        cache.TryGetValue(RevokedSessionCacheKeyFor(jti), out _).Should().BeFalse();
    }

    [Fact]
    public void Invalidate_DifferentJti_DoesNotAffectOtherEntries()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        cache.Set(RevokedSessionCacheKeyFor("jti-a"), false);
        cache.Set(RevokedSessionCacheKeyFor("jti-b"), false);

        var sut = new RevokedSessionCache(cache);
        sut.Invalidate("jti-a");

        cache.TryGetValue(RevokedSessionCacheKeyFor("jti-a"), out _).Should().BeFalse();
        cache.TryGetValue(RevokedSessionCacheKeyFor("jti-b"), out _).Should().BeTrue();
    }

    // Mirrors RevokedSessionCache's internal key convention so the test doesn't depend on
    // reflection to reach the `internal static CacheKey` helper.
    private static string RevokedSessionCacheKeyFor(string jti) => $"revoked-session:{jti}";
}
