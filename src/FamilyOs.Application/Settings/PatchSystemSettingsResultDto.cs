namespace FamilyOs.Application.Settings;

/// <summary>
/// The MVP handler doesn't persist anything (settings live in env vars/appsettings.json) - this
/// tells the caller honestly rather than returning a false-success 204 (code-review-teendok
/// C-A10).
/// </summary>
public sealed record PatchSystemSettingsResultDto(bool Applied, string Note);
