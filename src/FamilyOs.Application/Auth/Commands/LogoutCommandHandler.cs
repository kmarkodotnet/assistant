using FamilyOs.Application.Abstractions.Common;
using FamilyOs.Application.Abstractions.Auth;
using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Domain.Entities;
using MediatR;
using Microsoft.AspNetCore.Http;

namespace FamilyOs.Application.Auth.Commands;

public sealed class LogoutCommandHandler(
    IFamilyOsDbContext db,
    IClock clock,
    IHttpContextAccessor httpContextAccessor,
    IRevokedSessionCache revokedSessionCache)
    : IRequestHandler<LogoutCommand>
{
    public async Task Handle(LogoutCommand request, CancellationToken cancellationToken)
    {
        var jti = httpContextAccessor.HttpContext?.User.FindFirst("jti")?.Value;
        if (!string.IsNullOrWhiteSpace(jti))
        {
            var revoked = RevokedSession.Create(jti, clock.UtcNow);
            db.RevokedSessions.Add(revoked);
            await db.SaveChangesAsync(cancellationToken);

            // Evict immediately so this jti stops validating right away instead of waiting
            // out RevokedSessionChecker's cache TTL.
            revokedSessionCache.Invalidate(jti);
        }
    }
}
