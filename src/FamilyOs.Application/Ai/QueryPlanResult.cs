namespace FamilyOs.Application.Ai;

public enum QueryPlanIntent { Filter, Lookup, Find, Summarize, Aggregate, Qa }

public sealed record QueryPlanDateRange(DateOnly? From, DateOnly? To);

public sealed record QueryPlanFilters(
    string[]? Topics,
    string? FamilyMember,
    QueryPlanDateRange? DateRange,
    string[]? DocKinds);

public sealed record QueryPlanResult(
    QueryPlanIntent Intent,
    QueryPlanFilters? Filters,
    string? RewrittenQuery,
    double Confidence);
