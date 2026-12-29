using FamilyOs.Application.Abstractions.Common;
using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Tasks.Dtos;
using FamilyOs.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace FamilyOs.Application.Tasks;

public sealed class ListTasksQueryHandler : IRequestHandler<ListTasksQuery, IReadOnlyList<TaskListItemDto>>
{
    private readonly IFamilyOsDbContext _db;
    private readonly ICurrentUserAccessor _currentUser;

    public ListTasksQueryHandler(IFamilyOsDbContext db, ICurrentUserAccessor currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task<IReadOnlyList<TaskListItemDto>> Handle(
        ListTasksQuery request,
        CancellationToken cancellationToken)
    {
        var baseQuery = _db.Tasks.AsNoTracking();

        // RBAC (REQ-RBAC-03): Child csak a hozzá kötött, nem-privát feladatokat láthatja —
        // lásd ListDocumentsQueryHandler/FamilyOsAuthorizationService.CanReadTask ugyanezt a mintát.
        var query = _currentUser.Role == nameof(UserRole.Child)
            ? baseQuery.Where(t => !t.IsPrivate && t.AssignedToFamilyMemberId == _currentUser.FamilyMemberId)
            : baseQuery.Where(t => !t.IsPrivate || t.CreatedByUserAccountId == request.UserId);

        if (request.Status.HasValue)
            query = query.Where(t => t.Status == request.Status.Value);

        if (request.AssignedToFamilyMemberId.HasValue)
            query = query.Where(t => t.AssignedToFamilyMemberId == request.AssignedToFamilyMemberId.Value);

        if (request.Priority.HasValue)
            query = query.Where(t => t.Priority == request.Priority.Value);

        if (request.Origin.HasValue)
            query = query.Where(t => t.Origin == request.Origin.Value);

        return await query
            .OrderByDescending(t => t.CreatedUtc)
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .Select(t => new TaskListItemDto
            {
                Id = t.Id,
                Title = t.Title,
                Description = t.Description,
                DueDateUtc = t.DueDateUtc,
                Status = t.Status.ToString(),
                Priority = t.Priority.ToString(),
                Origin = t.Origin.ToString(),
                AssignedToFamilyMemberId = t.AssignedToFamilyMemberId,
                CreatedUtc = t.CreatedUtc,
                SourceDocumentId = t.SourceDocumentId,
                SourceDocumentTitle = t.SourceDocument != null ? t.SourceDocument.Title : null,
                CardSummary = !string.IsNullOrWhiteSpace(t.Description)
                    ? t.Description
                    : (t.SourceDocumentId != null
                        ? _db.DocumentSummaries
                            .Where(s => s.DocumentId == t.SourceDocumentId && s.IsCurrent)
                            .Select(s => s.Content)
                            .FirstOrDefault()
                        : null),
            })
            .ToListAsync(cancellationToken);
    }
}
