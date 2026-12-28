using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Common.Errors;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace FamilyOs.Application.Tags;

public sealed class DeleteTagCommandHandler : IRequestHandler<DeleteTagCommand>
{
    private readonly IFamilyOsDbContext _db;

    public DeleteTagCommandHandler(IFamilyOsDbContext db) => _db = db;

    public async Task Handle(DeleteTagCommand request, CancellationToken cancellationToken)
    {
        var tag = await _db.Tags.FirstOrDefaultAsync(t => t.Id == request.Id, cancellationToken)
            ?? throw new NotFoundException("Tag", request.Id);

        if (tag.UsageCount > 0 && !request.Force)
            throw new ConflictException(
                $"A(z) '{tag.Name}' címke {tag.UsageCount} helyen van használatban. A törléshez force=true szükséges.");

        _db.Tags.Remove(tag);
        await _db.SaveChangesAsync(cancellationToken);
    }
}
