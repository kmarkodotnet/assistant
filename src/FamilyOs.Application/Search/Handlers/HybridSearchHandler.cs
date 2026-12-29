using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Ai;
using FamilyOs.Application.Common.Errors;
using FamilyOs.Application.Search.Dtos;
using FamilyOs.Application.Search.Rrf;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FamilyOs.Application.Search.Handlers;

public sealed class HybridSearchHandler
{
    private readonly ISemanticSearchService _semanticSearch;
    private readonly IQueryEmbeddingCache _embeddingCache;
    private readonly FtsSearchHandler _ftsHandler;
    private readonly IFamilyOsDbContext _db;
    private readonly QueryExpander _queryExpander;
    private readonly bool _multiQueryEnabled;

    public HybridSearchHandler(
        ISemanticSearchService semanticSearch,
        IQueryEmbeddingCache embeddingCache,
        FtsSearchHandler ftsHandler,
        IFamilyOsDbContext db,
        QueryExpander queryExpander,
        IOptions<AiMultiQueryOptions> multiQueryOptions)
    {
        _semanticSearch = semanticSearch;
        _embeddingCache = embeddingCache;
        _ftsHandler = ftsHandler;
        _db = db;
        _queryExpander = queryExpander;
        _multiQueryEnabled = multiQueryOptions.Value.Enabled;
    }

    public async Task<(SearchResponse response, IReadOnlyList<(string chunkId, string content)> topChunks)>
        SearchWithChunksAsync(SearchRequest req, Guid? userId, string? role, Guid? familyMemberId, CancellationToken ct)
    {
        // Run FTS and semantic in parallel.
        // Restrict FTS to entity types that have semantic embeddings (documents, notes).
        var ftsReq = new SearchRequest
        {
            Query = req.Query,
            Mode = req.Mode,
            EntityTypes = ["documents", "notes", "tasks", "deadlines"],
            TopicSlugs = req.TopicSlugs,
            TagNames = req.TagNames,
            From = req.From,
            To = req.To,
            RelatedFamilyMemberId = req.RelatedFamilyMemberId,
            Page = req.Page,
            PageSize = req.PageSize,
        };
        var embeddingTask = _embeddingCache.GetOrComputeAsync(req.Query, ct);
        var ftsTask = _ftsHandler.SearchAsync(ftsReq, userId, role, familyMemberId, ct);

        await System.Threading.Tasks.Task.WhenAll(embeddingTask, ftsTask);

        var embedding = await embeddingTask;
        var ftsResponse = await ftsTask;

        // Multi-query expansion (07-llm-melyebb-integracio B2, default OFF): embed up to 2
        // LLM-generated rephrasings ALONGSIDE the original, so RRF below fuses one vector-ranked
        // list per query variant instead of just one. Disabled (or an expansion failure) leaves
        // queryEmbeddings with exactly the original embedding — bit-identical to the pre-B2 path.
        var queryEmbeddings = new List<float[]> { embedding };
        if (_multiQueryEnabled)
        {
            var alternatives = await _queryExpander.ExpandAsync(req.Query, ct);
            foreach (var alt in alternatives)
            {
                try
                {
                    queryEmbeddings.Add(await _embeddingCache.GetOrComputeAsync(alt, ct));
                }
                catch (InfrastructureException)
                {
                    // Skip this alternative — the original query's embedding is already queued.
                }
            }
        }

        // Lower threshold for Q&A context gathering; hits will be filtered further by RRF score.
        var semanticHitLists = new List<IReadOnlyList<SemanticHit>>();
        foreach (var qEmbedding in queryEmbeddings)
            semanticHitLists.Add(await _semanticSearch.SearchAsync(qEmbedding, req.PageSize * 2, userId, role, familyMemberId, minSimilarity: 0.20, ct));

        var mergedHits = semanticHitLists.SelectMany(h => h).ToList();

        // Build entity type map (semantic hits take precedence for type resolution)
        var entityTypeMap = new Dictionary<Guid, string>();
        foreach (var hit in ftsResponse.Hits)
            entityTypeMap[hit.EntityId] = hit.EntityType;
        foreach (var hit in mergedHits)
            entityTypeMap[hit.EntityId] = hit.EntityType;

        // Build ranked lists for RRF — one per query variant (just the original when multi-query
        // is off/failed), fused with the SAME algorithm/default k=60 as before B2.
        var ftsRanked = ftsResponse.Hits.Select(h => h.EntityId).ToList();
        var vectorRankedLists = semanticHitLists
            .Select(hits => (IReadOnlyList<Guid>)hits
                .GroupBy(h => h.EntityId)
                .Select(g => g.OrderByDescending(x => x.Score).First().EntityId)
                .ToList())
            .ToList();

        var allRankedLists = new List<IReadOnlyList<Guid>> { ftsRanked };
        allRankedLists.AddRange(vectorRankedLists);
        var fused = ReciprocalRankFusion.Fuse(allRankedLists);

        var pagedIds = fused
            .Skip((req.Page - 1) * req.PageSize)
            .Take(req.PageSize)
            .Select(f => f.id)
            .ToList();

        // Fetch titles per entity type
        var docIds = pagedIds.Where(id => entityTypeMap.GetValueOrDefault(id) == "document").ToList();
        var noteIds = pagedIds.Where(id => entityTypeMap.GetValueOrDefault(id) == "note").ToList();
        var taskIds = pagedIds.Where(id => entityTypeMap.GetValueOrDefault(id) == "task").ToList();
        var deadlineIds = pagedIds.Where(id => entityTypeMap.GetValueOrDefault(id) == "deadline").ToList();

        var docTitles = docIds.Count > 0
            ? await _db.Documents.AsNoTracking()
                .Where(d => docIds.Contains(d.Id))
                .Select(d => new { d.Id, d.Title })
                .ToDictionaryAsync(d => d.Id, d => d.Title, ct)
            : new Dictionary<Guid, string>();

        var noteTitles = noteIds.Count > 0
            ? await _db.Notes.AsNoTracking()
                .Where(n => noteIds.Contains(n.Id))
                .Select(n => new { n.Id, n.Title })
                .ToDictionaryAsync(n => n.Id, n => n.Title, ct)
            : new Dictionary<Guid, string>();

        var taskTitles = taskIds.Count > 0
            ? await _db.Tasks.AsNoTracking()
                .Where(t => taskIds.Contains(t.Id))
                .Select(t => new { t.Id, t.Title })
                .ToDictionaryAsync(t => t.Id, t => t.Title, ct)
            : new Dictionary<Guid, string>();

        var deadlineTitles = deadlineIds.Count > 0
            ? await _db.Deadlines.AsNoTracking()
                .Where(d => deadlineIds.Contains(d.Id))
                .Select(d => new { d.Id, d.Title })
                .ToDictionaryAsync(d => d.Id, d => d.Title, ct)
            : new Dictionary<Guid, string>();

        var scoreMap = fused.ToDictionary(f => f.id, f => f.score);

        var hits = pagedIds.Select(id =>
        {
            var entityType = entityTypeMap.GetValueOrDefault(id, "document");
            var title = entityType switch
            {
                "note" => noteTitles.GetValueOrDefault(id, string.Empty),
                "task" => taskTitles.GetValueOrDefault(id, string.Empty),
                "deadline" => deadlineTitles.GetValueOrDefault(id, string.Empty),
                _ => docTitles.GetValueOrDefault(id, string.Empty),
            };
            var snippet = mergedHits.FirstOrDefault(h => h.EntityId == id)?.Snippet;

            return new SearchHit
            {
                EntityType = entityType,
                EntityId = id,
                Title = title,
                Score = scoreMap.GetValueOrDefault(id),
                Snippet = snippet,
            };
        }).ToList();

        // Dedupe by chunk (the same chunk can surface under multiple query variants) and re-sort
        // by score — with a single query list this is a no-op (already unique/SQL-sorted), so
        // the multi-query-off path stays bit-identical to before.
        var topChunks = mergedHits
            .GroupBy(h => h.ChunkId)
            .Select(g => g.OrderByDescending(x => x.Score).First())
            .OrderByDescending(h => h.Score)
            .Take(20)
            .Select(h => (chunkId: h.ChunkId.ToString(), content: h.Snippet))
            .ToList();

        var response = new SearchResponse
        {
            Hits = hits,
            TotalCount = fused.Count,
            ModeUsed = SearchMode.Semantic,
        };

        return (response, topChunks);
    }

    public async Task<SearchResponse> SearchAsync(SearchRequest req, Guid? userId, string? role, Guid? familyMemberId, CancellationToken ct)
    {
        var (response, _) = await SearchWithChunksAsync(req, userId, role, familyMemberId, ct);
        return response;
    }
}
