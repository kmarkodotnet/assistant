using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Common.Errors;
using FamilyOs.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace FamilyOs.Application.Users.Commands;

public sealed class DeleteUserAccountCommandHandler(IFamilyOsDbContext db)
    : IRequestHandler<DeleteUserAccountCommand>
{
    public async Task Handle(DeleteUserAccountCommand request, CancellationToken cancellationToken)
    {
        var account = await db.UserAccounts
            .Include(u => u.FamilyMember)
            .FirstOrDefaultAsync(u => u.Id == request.Id, cancellationToken)
            ?? throw new NotFoundException("UserAccount", request.Id);

        if (account.Role == UserRole.Admin && account.IsActive && account.DeletedUtc is null)
        {
            var otherActiveAdmins = await db.UserAccounts.CountAsync(
                u => u.Id != account.Id && u.Role == UserRole.Admin && u.IsActive && u.DeletedUtc == null,
                cancellationToken);
            if (otherActiveAdmins == 0)
                throw new ConflictException("Az utolsó Admin fiók nem törölhető.");
        }

        account.SoftDelete();
        account.FamilyMember.MarkHasUserAccount(false);
        await db.SaveChangesAsync(cancellationToken);
    }
}
