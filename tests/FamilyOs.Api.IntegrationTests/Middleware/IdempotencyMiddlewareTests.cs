using System.Security.Claims;
using System.Text;
using FamilyOs.Api.Middleware;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;

namespace FamilyOs.Api.IntegrationTests.Middleware;

[Trait("Category", "Unit")]
public sealed class IdempotencyMiddlewareTests
{
    private static DefaultHttpContext BuildContext(string? sub, string idempotencyKey, string method = "POST")
    {
        var context = new DefaultHttpContext
        {
            Response = { Body = new MemoryStream() },
        };
        context.Request.Method = method;
        context.Request.Headers["Idempotency-Key"] = idempotencyKey;

        if (sub is not null)
        {
            var identity = new ClaimsIdentity([new Claim("sub", sub)], "TestAuth");
            context.User = new ClaimsPrincipal(identity);
        }

        return context;
    }

    private static IConfiguration BuildConfiguration() => new ConfigurationBuilder().Build();

    private static string ReadBody(HttpContext context)
    {
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body, leaveOpen: true);
        return reader.ReadToEnd();
    }

    [Fact]
    public async Task DifferentUsers_SameIdempotencyKey_GetIndependentResponses()
    {
        // Arrange
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var callCount = 0;

        RequestDelegate next = async ctx =>
        {
            callCount++;
            ctx.Response.StatusCode = 201;
            ctx.Response.ContentType = "application/json";
            var sub = ctx.User.FindFirst("sub")!.Value;
            await ctx.Response.Body.WriteAsync(Encoding.UTF8.GetBytes($"{{\"caller\":\"{sub}\"}}"));
        };

        var middleware = new IdempotencyMiddleware(next, cache, BuildConfiguration());

        // Act — two different users reuse the exact same Idempotency-Key
        var ctxUser1 = BuildContext("user-1", "shared-key");
        await middleware.InvokeAsync(ctxUser1);

        var ctxUser2 = BuildContext("user-2", "shared-key");
        await middleware.InvokeAsync(ctxUser2);

        // Assert — both requests actually ran, and each got its own response
        callCount.Should().Be(2);
        ReadBody(ctxUser1).Should().Contain("user-1");
        ReadBody(ctxUser2).Should().Contain("user-2");
    }

    [Fact]
    public async Task FailedResponse_IsNotCached_RetryWithSameKeyReexecutes()
    {
        // Arrange
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var callCount = 0;

        RequestDelegate next = async ctx =>
        {
            callCount++;
            ctx.Response.StatusCode = callCount == 1 ? StatusCodes.Status500InternalServerError : StatusCodes.Status200OK;
            await ctx.Response.Body.WriteAsync(Encoding.UTF8.GetBytes($"attempt-{callCount}"));
        };

        var middleware = new IdempotencyMiddleware(next, cache, BuildConfiguration());

        // Act
        var ctx1 = BuildContext("user-1", "retry-key");
        await middleware.InvokeAsync(ctx1);

        var ctx2 = BuildContext("user-1", "retry-key");
        await middleware.InvokeAsync(ctx2);

        // Assert — the 500 was not cached, so the retry actually re-ran the handler
        ctx1.Response.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
        ctx2.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
        callCount.Should().Be(2);
    }

    [Fact]
    public async Task SuccessResponse_IsCached_HandlerRunsOnlyOnce()
    {
        // Arrange
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var callCount = 0;

        RequestDelegate next = async ctx =>
        {
            callCount++;
            ctx.Response.StatusCode = StatusCodes.Status201Created;
            ctx.Response.ContentType = "application/json";
            await ctx.Response.Body.WriteAsync(Encoding.UTF8.GetBytes($"{{\"callCount\":{callCount}}}"));
        };

        var middleware = new IdempotencyMiddleware(next, cache, BuildConfiguration());

        // Act
        var ctx1 = BuildContext("user-1", "success-key");
        await middleware.InvokeAsync(ctx1);
        var body1 = ReadBody(ctx1);

        var ctx2 = BuildContext("user-1", "success-key");
        await middleware.InvokeAsync(ctx2);
        var body2 = ReadBody(ctx2);

        // Assert — the handler only ran once; the replay got the exact cached response
        callCount.Should().Be(1);
        ctx2.Response.StatusCode.Should().Be(StatusCodes.Status201Created);
        body2.Should().Be(body1);
        body1.Should().Contain("\"callCount\":1");
    }

    [Fact]
    public async Task UnauthenticatedRequest_IsNeverCached()
    {
        // Arrange
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var callCount = 0;

        RequestDelegate next = async ctx =>
        {
            callCount++;
            ctx.Response.StatusCode = StatusCodes.Status200OK;
            await ctx.Response.Body.WriteAsync(Encoding.UTF8.GetBytes("ok"));
        };

        var middleware = new IdempotencyMiddleware(next, cache, BuildConfiguration());

        // Act — no "sub" claim, i.e. anonymous caller
        var ctx1 = BuildContext(sub: null, idempotencyKey: "anon-key");
        await middleware.InvokeAsync(ctx1);

        var ctx2 = BuildContext(sub: null, idempotencyKey: "anon-key");
        await middleware.InvokeAsync(ctx2);

        // Assert — both calls hit the handler; nothing was cached for anonymous callers
        callCount.Should().Be(2);
    }
}
