using Microsoft.Extensions.Caching.Memory;

namespace FamilyOs.Api.Middleware;

public sealed class IdempotencyMiddleware(RequestDelegate next, IMemoryCache cache, IConfiguration configuration)
{
    private sealed record CachedResponse(byte[] Body, int StatusCode, string ContentType);

    public async Task InvokeAsync(HttpContext context)
    {
        if (!HttpMethods.IsPost(context.Request.Method))
        {
            await next(context);
            return;
        }

        if (!context.Request.Headers.TryGetValue("Idempotency-Key", out var keyValues))
        {
            await next(context);
            return;
        }

        // Idempotency is a per-user contract (api-design.md §1.9): an unauthenticated caller
        // has no (user, key) identity to scope the cache to, so it passes through uncached
        // rather than sharing a common "anon" bucket across callers.
        var sub = context.User.FindFirst("sub")?.Value;
        if (string.IsNullOrEmpty(sub))
        {
            await next(context);
            return;
        }

        var cacheKey = $"{sub}:{keyValues.FirstOrDefault()}";

        if (cache.TryGetValue(cacheKey, out CachedResponse? cached) && cached is not null)
        {
            context.Response.StatusCode = cached.StatusCode;
            context.Response.ContentType = cached.ContentType;
            await context.Response.Body.WriteAsync(cached.Body);
            return;
        }

        var originalBody = context.Response.Body;
        using var ms = new MemoryStream();
        context.Response.Body = ms;

        try
        {
            await next(context);
        }
        catch
        {
            // Restore the original body so outer middleware (e.g. error handlers) can write to it.
            context.Response.Body = originalBody;
            throw;
        }

        ms.Position = 0;
        var body = ms.ToArray();

        // Only a successful response is a safe replay target — caching a failure would make
        // the client's retry get stuck on that failure for the rest of the TTL window.
        if (context.Response.StatusCode is >= 200 and < 300)
        {
            var ttlHours = configuration.GetValue("Idempotency:TtlHours", 24);
            cache.Set(
                cacheKey,
                new CachedResponse(body, context.Response.StatusCode, context.Response.ContentType ?? "application/json"),
                new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(ttlHours) });
        }

        context.Response.Body = originalBody;
        await originalBody.WriteAsync(body);
    }
}
