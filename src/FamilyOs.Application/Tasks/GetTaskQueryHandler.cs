using FamilyOs.Application.Abstractions.Common;
using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Common.Errors;
using FamilyOs.Application.Tasks.Dtos;
using FamilyOs.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace FamilyOs.Application.Tasks;

public sealed class GetTaskQueryHandler : IRequestHandler<GetTaskQuery, TaskDto>
{
    private readonly IFamilyOsDbContext _db;
    private readonly ICurrentUserAccessor _currentUser;

    public GetTaskQueryHandler(IFamilyOsDbContext db, ICurrentUserAccessor currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task<TaskDto> Handle(GetTaskQuery request, CancellationToken cancellationToken)
    {
        var task = await _db.Tasks
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == request.TaskId, cancellationToken)
            ?? throw new NotFoundException("Task", request.TaskId);

        // RBAC (REQ-RBAC-03): Child csak a hozzá kötött, nem-privát feladatot láthatja.
        // Nem létezés-szivárgó 404-et adunk 403 helyett, ha a hívó nem láthatja a rekordot.
        var canView = _currentUser.Role == nameof(UserRole.Child)
            ? !task.IsPrivate && task.AssignedToFamilyMemberId == _currentUser.FamilyMemberId
            : !task.IsPrivate || task.CreatedByUserAccountId == request.UserId;

        if (!canView)
            throw new NotFoundException("Task", request.TaskId);

        return CreateTaskCommandHandler.MapToDto(task);
    }
}
