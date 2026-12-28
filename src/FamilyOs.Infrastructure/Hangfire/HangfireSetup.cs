using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace FamilyOs.Infrastructure.Hangfire;

public static class HangfireSetup
{
    public static IServiceCollection AddFamilyOsHangfire(
        this IServiceCollection services,
        string connectionString)
    {
        services.AddHangfire(config => config
            .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
            .UseSimpleAssemblyNameTypeSerializer()
            .UseRecommendedSerializerSettings()
            .UsePostgreSqlStorage(
                opts => opts.UseNpgsqlConnection(connectionString),
                new PostgreSqlStorageOptions { SchemaName = "hangfire" }));

        return services;
    }

    /// <summary>
    /// Mounts the Hangfire dashboard at /hangfire, gated to authenticated Admin users
    /// (REQ-ADMIN-06). BUG-11 (docs/qa/bugs-2026-12-28.md): Hangfire's own DashboardOptions
    /// path returns 401/403 when HangfireAdminAuthorizationFilter.Authorize() returns false —
    /// that would leak the route's existence to anyone probing it. A plain middleware runs
    /// FIRST and short-circuits with 404 for anyone who isn't an authenticated Admin, so the
    /// Hangfire middleware itself is only ever reached by an already-authorized caller.
    /// </summary>
    public static IApplicationBuilder UseFamilyOsHangfireDashboard(this IApplicationBuilder app)
    {
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments("/hangfire"))
            {
                var user = context.User;
                if (user.Identity?.IsAuthenticated != true || !user.IsInRole("Admin"))
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }
            }

            await next();
        });

        app.UseHangfireDashboard("/hangfire", new DashboardOptions
        {
            Authorization = [new HangfireAdminAuthorizationFilter()],
        });

        return app;
    }
}
