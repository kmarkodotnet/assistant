using FamilyOs.Application.Abstractions.Auth;
using Microsoft.Extensions.Caching.Memory;

namespace FamilyOs.Infrastructure.Auth;

public sealed class RevokedSessionCache(IMemoryCache cache) : IRevokedSessionCache
{
    public void Invalidate(string jti) => cache.Remove(CacheKey(jti));

    internal static string CacheKey(string jti) => $"revoked-session:{jti}";
}
