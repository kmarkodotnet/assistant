namespace FamilyOs.Application.Insights;

/// <summary>07-llm-melyebb-integracio C3 — opt-in, default OFF ("flag-off = semmi nem fut").</summary>
public sealed class WeeklyInsightsOptions
{
    public const string Section = "Ai:Insights";

    public bool Enabled { get; set; }
    public int LookbackDays { get; set; } = 7;
}
