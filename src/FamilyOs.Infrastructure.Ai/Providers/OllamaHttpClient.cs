using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using FamilyOs.Application.Common.Errors;
using FamilyOs.Infrastructure.Ai.Options;
using Microsoft.Extensions.Options;

namespace FamilyOs.Infrastructure.Ai.Providers;

public sealed class OllamaHttpClient
{
    private readonly HttpClient _http;
    private readonly OllamaOptions _options;
    private readonly OllamaConcurrencyGate _gate;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public OllamaHttpClient(HttpClient http, IOptions<OllamaOptions> options, OllamaConcurrencyGate gate)
    {
        _http = http;
        _options = options.Value;
        _gate = gate;
        _http.BaseAddress = new Uri(_options.BaseUrl);
        // No fixed HttpClient.Timeout here — PostChatAsync applies a per-task timeout (F7) via a
        // linked CancellationTokenSource instead, since HttpClient.Timeout is fixed at construction
        // and can't vary per call.
        _http.Timeout = Timeout.InfiniteTimeSpan;
    }

    public async Task<(string Content, int InputTokens, int OutputTokens)> PostChatAsync(
        string model,
        string systemPrompt,
        string userPrompt,
        OllamaInferenceOptions inferenceOpts,
        CancellationToken ct = default)
    {
        var request = new OllamaChatRequest
        {
            Model = model,
            Messages =
            [
                new OllamaMessage { Role = "system", Content = systemPrompt },
                new OllamaMessage { Role = "user",   Content = userPrompt   },
            ],
            Stream = false,
            Format = inferenceOpts.JsonMode ? "json" : null,
            KeepAlive = inferenceOpts.KeepAlive,
            Options = new OllamaRequestOptions
            {
                NumCtx = inferenceOpts.NumCtx,
                Temperature = inferenceOpts.Temperature,
                Seed = inferenceOpts.Seed,
            },
        };

        var timeoutSeconds = inferenceOpts.TimeoutSeconds ?? _options.TimeoutSeconds;
        using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);

        HttpResponseMessage response;
        try
        {
            using var lease = await _gate.AcquireAsync(ct);
            response = await _http.PostAsJsonAsync("/api/chat", request, JsonOptions, linkedCts.Token);
        }
        catch (HttpRequestException ex)
        {
            throw new AiProviderUnavailableException($"Ollama chat request failed: {ex.Message}", ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new AiProviderUnavailableException("Ollama chat request timed out.", ex);
        }

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            throw new AiProviderUnavailableException(
                $"Ollama returned HTTP {(int)response.StatusCode}: {body}");
        }

        var result = await response.Content.ReadFromJsonAsync<OllamaChatResponse>(JsonOptions, ct)
            ?? throw new AiProviderUnavailableException("Ollama returned an empty response.");

        return (
            Content: result.Message?.Content ?? string.Empty,
            InputTokens: result.PromptEvalCount,
            OutputTokens: result.EvalCount
        );
    }

    /// <summary>
    /// Streaming variant (07-llm-melyebb-integracio A2) — yields each NDJSON line's
    /// <c>message.content</c> delta as Ollama produces it, instead of waiting for the full
    /// response. Same request shape as <see cref="PostChatAsync"/> otherwise (model, format,
    /// options, concurrency gate, per-task timeout) — only <c>stream</c> differs.
    /// </summary>
    public async IAsyncEnumerable<string> PostChatStreamAsync(
        string model,
        string systemPrompt,
        string userPrompt,
        OllamaInferenceOptions inferenceOpts,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        var request = new OllamaChatRequest
        {
            Model = model,
            Messages =
            [
                new OllamaMessage { Role = "system", Content = systemPrompt },
                new OllamaMessage { Role = "user",   Content = userPrompt   },
            ],
            Stream = true,
            Format = inferenceOpts.JsonMode ? "json" : null,
            KeepAlive = inferenceOpts.KeepAlive,
            Options = new OllamaRequestOptions
            {
                NumCtx = inferenceOpts.NumCtx,
                Temperature = inferenceOpts.Temperature,
                Seed = inferenceOpts.Seed,
            },
        };

        var timeoutSeconds = inferenceOpts.TimeoutSeconds ?? _options.TimeoutSeconds;
        using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);
        using var lease = await _gate.AcquireAsync(ct);

        using var requestMessage = new HttpRequestMessage(HttpMethod.Post, "/api/chat")
        {
            Content = JsonContent.Create(request, options: JsonOptions),
        };

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(
                requestMessage, HttpCompletionOption.ResponseHeadersRead, linkedCts.Token);
        }
        catch (HttpRequestException ex)
        {
            throw new AiProviderUnavailableException($"Ollama chat stream request failed: {ex.Message}", ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new AiProviderUnavailableException("Ollama chat stream request timed out.", ex);
        }

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(linkedCts.Token);
            throw new AiProviderUnavailableException(
                $"Ollama returned HTTP {(int)response.StatusCode}: {body}");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(linkedCts.Token);
        using var reader = new StreamReader(stream);

        while (true)
        {
            var line = await reader.ReadLineAsync(linkedCts.Token);
            if (line is null) yield break;
            if (line.Length == 0) continue;

            OllamaChatResponse? chunk;
            try
            {
                chunk = JsonSerializer.Deserialize<OllamaChatResponse>(line, JsonOptions);
            }
            catch (JsonException)
            {
                continue; // malformed line — skip rather than abort an otherwise-good stream
            }

            if (chunk?.Message?.Content is { Length: > 0 } content)
                yield return content;

            if (chunk?.Done == true)
                yield break;
        }
    }

    // ----- DTOs -----

    private sealed class OllamaChatRequest
    {
        [JsonPropertyName("model")]
        public string Model { get; set; } = string.Empty;

        [JsonPropertyName("messages")]
        public List<OllamaMessage> Messages { get; set; } = [];

        [JsonPropertyName("stream")]
        public bool Stream { get; set; }

        [JsonPropertyName("format")]
        public string? Format { get; set; }

        [JsonPropertyName("keep_alive")]
        public string? KeepAlive { get; set; }

        [JsonPropertyName("options")]
        public OllamaRequestOptions? Options { get; set; }
    }

    private sealed class OllamaRequestOptions
    {
        [JsonPropertyName("num_ctx")]
        public int NumCtx { get; set; }

        [JsonPropertyName("temperature")]
        public double Temperature { get; set; }

        [JsonPropertyName("seed")]
        public int? Seed { get; set; }
    }

    private sealed class OllamaMessage
    {
        [JsonPropertyName("role")]
        public string Role { get; set; } = string.Empty;

        [JsonPropertyName("content")]
        public string Content { get; set; } = string.Empty;
    }

    private sealed class OllamaChatResponse
    {
        [JsonPropertyName("message")]
        public OllamaMessage? Message { get; set; }

        [JsonPropertyName("prompt_eval_count")]
        public int PromptEvalCount { get; set; }

        [JsonPropertyName("eval_count")]
        public int EvalCount { get; set; }

        [JsonPropertyName("done")]
        public bool Done { get; set; }
    }
}
