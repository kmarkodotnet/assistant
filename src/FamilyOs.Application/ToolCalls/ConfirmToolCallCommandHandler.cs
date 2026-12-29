using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Abstractions.Common;
using FamilyOs.Application.Common.Abstractions;
using FamilyOs.Application.Common.Errors;
using FamilyOs.Application.Common.Options;
using FamilyOs.Domain.Enums;
using MediatR;
using Microsoft.Extensions.Options;

namespace FamilyOs.Application.ToolCalls;

/// <summary>api-design.md §16.3.1 — validate token → ITool.ExecuteAsync → explicit Approve audit.</summary>
public sealed class ConfirmToolCallCommandHandler(
    IToolCallTokenService tokenService,
    IToolCallReplayGuard replayGuard,
    IToolRegistry registry,
    ICurrentUserAccessor currentUser,
    IAuditLogger auditLogger,
    IOptions<AppOptions> appOptions)
    : IRequestHandler<ConfirmToolCallCommand, ConfirmToolCallResultDto>
{
    private static readonly JsonSerializerOptions AuditJsonOpts = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public async Task<ConfirmToolCallResultDto> Handle(ConfirmToolCallCommand request, CancellationToken cancellationToken)
    {
        if (currentUser.UserAccountId is not { } userAccountId)
            throw new UnauthorizedException("Bejelentkezés szükséges.");

        // A missing role claim means an invalid/incomplete session, not "an average adult" —
        // silently defaulting here would let a malformed session execute tool calls under the
        // wrong (more permissive) authorization assumption.
        if (currentUser.Role is not { } role)
            throw new UnauthorizedException("A munkamenet érvénytelen (hiányzó szerepkör). Kérjük, jelentkezzen be újra.");

        var validation = tokenService.Validate(request.ProposalToken, userAccountId);
        if (!validation.Ok || validation.Envelope is not { } envelope)
        {
            throw validation.Error == ToolCallTokenError.UserMismatch
                ? new ForbiddenException("A javaslat nem az Ön munkamenetéhez tartozik.")
                : new UnauthorizedException("A javaslat lejárt vagy érvénytelen. Kérje újra a parancsot.");
        }

        // Replay guard (code review finding on c43dd87): create_reminder/create_deadline are
        // not idempotent like add_tag/assign_document, and the stateless token (ADR-0011 D1)
        // can otherwise be re-submitted (double-click, client retry) within its ~10 min TTL,
        // creating duplicate reminders/deadlines. First submission wins; every resubmission
        // of the same token is a conflict, not a fresh execution.
        if (!replayGuard.TryConsume(envelope.Jti, envelope.ExpiresUtc))
            throw new ConflictException("Ez a javaslat már végre lett hajtva.");

        if (!registry.TryGet(envelope.Tool, out var tool))
            throw new UnauthorizedException("Ismeretlen tool a javaslatban.");

        var ctx = new ToolExecutionContext(
            userAccountId, currentUser.FamilyMemberId, role, DateTime.UtcNow, appOptions.Value.TimeZone);

        ToolResult result;
        try
        {
            result = await tool.ExecuteAsync(envelope.Args, ctx, cancellationToken);
        }
        catch (NotFoundException)
        {
            // The referenced entity existed at resolve time (the token was signed) but has
            // since disappeared — api-design.md §16.3.1 asks for 422 here, distinct from the
            // plain 404 the underlying command would otherwise raise for "this ID never existed".
            throw new DomainBusinessRuleException("A hivatkozott elem időközben törlésre került.");
        }

        await auditLogger.LogAsync(
            AuditAction.Approve,
            userAccountId,
            entityType: $"ToolCall:{tool.Name}",
            entityId: result.ResultId,
            detailsJson: JsonSerializer.Serialize(new { toolName = tool.Name, resolvedArgs = envelope.Args }, AuditJsonOpts),
            ct: cancellationToken);

        return new ConfirmToolCallResultDto(true, result.ResultType, result.ResultId, result.Summary);
    }
}
