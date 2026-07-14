using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Common.Errors;
using FamilyOs.Infrastructure.Ai.Options;
using Microsoft.Extensions.Options;

namespace FamilyOs.Infrastructure.Ai.Providers;

public sealed class OllamaEmbedder : IEmbedder
{
    private readonly HttpClient _http;
    private readonly OllamaOptions _options;
    private readonly OllamaConcurrencyGate _gate;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Literal model name sent to the Ollama API — never the versioned <see cref="ModelName"/>.</summary>
    private const string PhysicalModelName = "nomic-embed-text:v1.5";

    /// <summary>Bumped whenever the task-prefix scheme changes, so old and new vectors never
    /// compare against each other (06-ai-minoseg-vegrehajtasi-terv F5).</summary>
    private const string PrefixSchemeVersion = "p1";

    /// <summary>Model-dependent prefix map: a future model swap (F6/ADR-0015) may use different
    /// prefixes, or none, without touching the embedding call sites.</summary>
    private static readonly Dictionary<string, (string Document, string Query)> TaskPrefixesByModel = new()
    {
        [PhysicalModelName] = ("search_document: ", "search_query: "),
    };

    public string ModelName => $"{PhysicalModelName}#{PrefixSchemeVersion}";
    public int Dimensions => 768;

    public OllamaEmbedder(HttpClient http, IOptions<OllamaOptions> options, OllamaConcurrencyGate gate)
    {
        _http = http;
        _options = options.Value;
        _gate = gate;
        _http.BaseAddress = new Uri(_options.BaseUrl);
        _http.Timeout = TimeSpan.FromSeconds(_options.TimeoutSeconds);
    }

    public async Task<float[]> EmbedAsync(string text, EmbeddingPurpose purpose, CancellationToken ct = default)
    {
        var embeddings = await EmbedBatchAsync([text], purpose, ct);
        return embeddings[0];
    }

    public async Task<float[][]> EmbedBatchAsync(IEnumerable<string> texts, EmbeddingPurpose purpose, CancellationToken ct = default)
    {
        var prefixed = texts.Select(t => ApplyPrefix(t, purpose)).ToArray();
        if (prefixed.Length == 0)
            return [];

        var request = new OllamaEmbedRequest
        {
            Model = PhysicalModelName,
            Input = prefixed,
        };

        HttpResponseMessage response;
        try
        {
            using var lease = await _gate.AcquireAsync(ct);
            response = await _http.PostAsJsonAsync("/api/embed", request, JsonOptions, ct);
        }
        catch (HttpRequestException ex)
        {
            throw new AiProviderUnavailableException($"Ollama embedding request failed: {ex.Message}", ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new AiProviderUnavailableException("Ollama embedding request timed out.", ex);
        }

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            throw new AiProviderUnavailableException(
                $"Ollama embedding returned HTTP {(int)response.StatusCode}: {body}");
        }

        var result = await response.Content.ReadFromJsonAsync<OllamaEmbedResponse>(JsonOptions, ct)
            ?? throw new AiProviderUnavailableException("Ollama embedding returned an empty response.");

        if (result.Embeddings is null || result.Embeddings.Length != prefixed.Length)
            throw new AiProviderUnavailableException(
                $"Ollama /api/embed returned {result.Embeddings?.Length ?? 0} embedding(s) for {prefixed.Length} input(s).");

        return result.Embeddings;
    }

    private static string ApplyPrefix(string text, EmbeddingPurpose purpose)
    {
        if (!TaskPrefixesByModel.TryGetValue(PhysicalModelName, out var prefixes))
            return text;

        var prefix = purpose == EmbeddingPurpose.Document ? prefixes.Document : prefixes.Query;
        return prefix + text;
    }

    // ----- DTOs -----

    private sealed class OllamaEmbedRequest
    {
        [JsonPropertyName("model")]
        public string Model { get; set; } = string.Empty;

        [JsonPropertyName("input")]
        public string[] Input { get; set; } = [];
    }

    private sealed class OllamaEmbedResponse
    {
        [JsonPropertyName("embeddings")]
        public float[][]? Embeddings { get; set; }
    }
}
