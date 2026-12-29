using FamilyOs.Application.Abstractions.Common;
using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Common.Errors;
using FamilyOs.Application.Deadlines.Dtos;
using FamilyOs.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace FamilyOs.Application.Deadlines;

public sealed class GetDeadlineQueryHandler : IRequestHandler<GetDeadlineQuery, DeadlineDto>
{
    private readonly IFamilyOsDbContext _db;
    private readonly ICurrentUserAccessor _currentUser;

    public GetDeadlineQueryHandler(IFamilyOsDbContext db, ICurrentUserAccessor currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task<DeadlineDto> Handle(GetDeadlineQuery request, CancellationToken cancellationToken)
    {
        var deadline = await _db.Deadlines
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == request.DeadlineId, cancellationToken)
            ?? throw new NotFoundException("Deadline", request.DeadlineId);

        // RBAC (REQ-RBAC-03): Child csak a hozzá kötött, nem-privát határidőt láthatja.
        // Nem létezés-szivárgó 404-et adunk 403 helyett, ha a hívó nem láthatja a rekordot.
        var canView = _currentUser.Role == nameof(UserRole.Child)
            ? !deadline.IsPrivate && deadline.RelatedFamilyMemberId == _currentUser.FamilyMemberId
            : !deadline.IsPrivate || deadline.CreatedByUserAccountId == request.UserId;

        if (!canView)
            throw new NotFoundException("Deadline", request.DeadlineId);

        return CreateDeadlineCommandHandler.MapToDto(deadline);
    }
}
