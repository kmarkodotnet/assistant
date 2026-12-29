using FamilyOs.Application.Abstractions.Common;
using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Common.Abstractions;
using FamilyOs.Application.Common.Errors;
using FamilyOs.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace FamilyOs.Application.Users.Commands;

public sealed class PatchUserAccountCommandHandler(
    IFamilyOsDbContext db,
    ICurrentUserAccessor currentUser,
    IAuditLogger auditLogger)
    : IRequestHandler<PatchUserAccountCommand>
{
    public async Task Handle(PatchUserAccountCommand request, CancellationToken cancellationToken)
    {
        var account = await db.UserAccounts
            .FirstOrDefaultAsync(u => u.Id == request.Id, cancellationToken)
            ?? throw new NotFoundException("UserAccount", request.Id);

        UserRole? newRole = null;
        if (request.Role is not null)
        {
            if (!Enum.TryParse<UserRole>(request.Role, out var parsedRole))
                throw new DomainBusinessRuleException($"Az '{request.Role}' szerepkör nem érvényes.");
            newRole = parsedRole;
        }

        var willDemote = newRole is not null && newRole != UserRole.Admin;
        var willDeactivate = request.IsActive is false;

        if (account.Role == UserRole.Admin && account.DeletedUtc is null && account.IsActive
            && (willDemote || willDeactivate))
        {
            var otherActiveAdmins = await db.UserAccounts.CountAsync(
                u => u.Id != account.Id && u.Role == UserRole.Admin && u.IsActive && u.DeletedUtc == null,
                cancellationToken);
            if (otherActiveAdmins == 0)
                throw new ConflictException(
                    "Az utolsó aktív Admin szerepköre nem fokozható le, és a fiók nem deaktiválható.");
        }

        var roleChanged = newRole is not null && account.Role != newRole;
        if (newRole is not null)
            account.ChangeRole(newRole.Value);

        if (request.IsActive.HasValue)
            account.SetActive(request.IsActive.Value);

        await db.SaveChangesAsync(cancellationToken);

        if (roleChanged)
        {
            await auditLogger.LogAsync(
                AuditAction.PermissionChange,
                currentUser.UserAccountId,
                entityType: "UserAccount",
                entityId: account.Id,
                detailsJson: JsonSerializer.Serialize(new { newRole = request.Role }),
                ct: cancellationToken);
        }
    }
}
