using MediatR;
using Microsoft.Extensions.Logging;

namespace FamilyOs.Application.Settings;

public sealed partial class PatchSystemSettingsCommandHandler(ILogger<PatchSystemSettingsCommandHandler> logger)
    : IRequestHandler<PatchSystemSettingsCommand, PatchSystemSettingsResultDto>
{
    private const string NotAppliedNote =
        "restart szükséges — a beállítás env-változóból él";

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "System settings patch accepted in-memory only (MVP). " +
                  "SMTP and retention config changes require an application restart after updating appsettings.json. " +
                  "Smtp={Smtp}, AuditRetentionDays={AuditRetentionDays}")]
    private static partial void LogSystemSettingsPatch(ILogger logger, SmtpSettingsDto? smtp, int? auditRetentionDays);

    public Task<PatchSystemSettingsResultDto> Handle(PatchSystemSettingsCommand request, CancellationToken cancellationToken)
    {
        LogSystemSettingsPatch(logger, request.Smtp, request.AuditRetentionDays);

        // No-op by design (MVP): nothing is actually persisted, so the response must say so
        // rather than implying success - see C-A10.
        return Task.FromResult(new PatchSystemSettingsResultDto(Applied: false, Note: NotAppliedNote));
    }
}
