using FamilyOs.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Claims;

namespace FamilyOs.Infrastructure.Auth;

public static class RevokedSessionChecker
{
    // 30 s is an accepted compromise at family scale (code-review-teendok T9): a just-revoked
    // session can stay valid for up to this long if something revokes it without going through
    // InvalidateCache (today only the logout route revokes, and it does call InvalidateCache,
    // so in practice this window only matters as a safety upper bound).
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(30);

    public static async Task ValidatePrincipalAsync(CookieValidatePrincipalContext ctx)
    {
        var jti = ctx.Principal?.FindFirstValue("jti");
        if (jti is null)
            return;

        var cache = ctx.HttpContext.RequestServices.GetRequiredService<IMemoryCache>();

        var isRevoked = await cache.GetOrCreateAsync(RevokedSessionCache.CacheKey(jti), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheTtl;
            var db = ctx.HttpContext.RequestServices.GetRequiredService<FamilyOsDbContext>();
            return await db.RevokedSessions.AnyAsync(r => r.SessionId == jti);
        });

        if (isRevoked)
        {
            ctx.RejectPrincipal();
            ctx.Response.StatusCode = 401;
        }
    }
}
