using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Common.Authorization;
using FamilyOs.Application.Common.Errors;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace FamilyOs.Application.Documents.RemoveDocumentTag;

/// <summary>
/// BUG-9 (docs/qa/bugs-2026-12-28.md) — replaces the DELETE /documents/{id}/tags/{tagId}
/// 501 stub (T-CBE-17). 1:1 mirrors RemoveDocumentTopicCommandHandler.
/// </summary>
public sealed class RemoveDocumentTagCommandHandler(
    IFamilyOsDbContext db,
    IFamilyOsAuthorizationService authService)
    : IRequestHandler<RemoveDocumentTagCommand>
{
    public async Task Handle(RemoveDocumentTagCommand cmd, CancellationToken cancellationToken)
    {
        var doc = await db.Documents
            .FirstOrDefaultAsync(d => d.Id == cmd.DocumentId, cancellationToken)
            ?? throw new NotFoundException("Document", cmd.DocumentId);

        if (!authService.CanWriteDocument(doc))
            throw new ForbiddenException("Nincs jogosultsága szerkeszteni ezt a dokumentumot.");

        var link = await db.DocumentTags
            .FirstOrDefaultAsync(dt => dt.DocumentId == cmd.DocumentId && dt.TagId == cmd.TagId, cancellationToken);

        if (link is null) return;

        db.DocumentTags.Remove(link);
        await db.SaveChangesAsync(cancellationToken);
    }
}
