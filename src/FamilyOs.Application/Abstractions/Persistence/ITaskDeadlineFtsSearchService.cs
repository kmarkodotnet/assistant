namespace FamilyOs.Application.Abstractions.Persistence;

public sealed record FtsHit(Guid EntityId, string Title, string? Snippet, double Rank);

public interface ITaskDeadlineFtsSearchService
{
    /// <summary>
    /// <paramref name="role"/>/<paramref name="familyMemberId"/> enforce the same Child
    /// visibility rule as <c>FamilyOsAuthorizationService.CanReadTask</c> (see security-privacy.md §4.3).
    /// </summary>
    Task<IReadOnlyList<FtsHit>> SearchTasksAsync(
        string query, Guid? userId, string? role, Guid? familyMemberId, int limit, bool suggestedOnly, CancellationToken ct);

    /// <summary>
    /// <paramref name="role"/>/<paramref name="familyMemberId"/> enforce the same Child
    /// visibility rule as <c>FamilyOsAuthorizationService.CanReadDeadline</c> (see security-privacy.md §4.3).
    /// </summary>
    Task<IReadOnlyList<FtsHit>> SearchDeadlinesAsync(
        string query, Guid? userId, string? role, Guid? familyMemberId, int limit, CancellationToken ct);
}
