namespace FamilyOs.Application.Insights;

/// <summary>One weekly insight (07-llm-melyebb-integracio C3) — "SuggestedCommand" is a Hungarian
/// natural-language instruction for the EXISTING Command-mode flow (never a pre-signed
/// proposal token: the token's ~10 minute TTL would long expire before the user reads a
/// days-old notification, so the confirm-gate is deliberately deferred to click-time).</summary>
public sealed record WeeklyInsight(string Text, IReadOnlyList<string> SourceIds, string? SuggestedCommand);
