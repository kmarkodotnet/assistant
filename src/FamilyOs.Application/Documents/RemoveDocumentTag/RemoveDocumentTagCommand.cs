using MediatR;

namespace FamilyOs.Application.Documents.RemoveDocumentTag;

public record RemoveDocumentTagCommand(Guid DocumentId, Guid TagId) : IRequest;
