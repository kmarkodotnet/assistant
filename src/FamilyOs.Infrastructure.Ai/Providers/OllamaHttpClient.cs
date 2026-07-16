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

    /// <summary>
    /// Ollama native tool-calling (07-llm-melyebb-integracio C1) — a single request/response
    /// round of a multi-turn agent loop. Unlike <see cref="PostChatAsync"/>, the caller supplies
    /// the FULL message history (including prior assistant tool_calls and tool-result messages),
    /// since this method is stateless per call; the caller (the agent loop) owns the growing
    /// conversation. Generic over tool shape (name/description/JSON-Schema) rather than coupling
    /// to <c>IReadOnlyTool</c> directly, keeping this class's only concern the Ollama wire format.
    /// </summary>
    public async Task<OllamaChatWithToolsResult> PostChatWithToolsAsync(
        string model,
        IReadOnlyList<OllamaChatMessage> messages,
        IReadOnlyList<OllamaToolDefinition> tools,
        OllamaInferenceOptions inferenceOpts,
        CancellationToken ct = default)
    {
        var request = new OllamaChatRequest
        {
            Model = model,
            Messages = messages.Select(ToWireMessage).ToList(),
            Stream = false,
            // Deliberately NOT inferenceOpts.JsonMode here — Ollama's native tool-calling and its
            // whole-response format:json are separate mechanisms; forcing format:json on a
            // tool-calling turn conflicts with the model emitting a structured tool_calls message.
            Format = null,
            KeepAlive = inferenceOpts.KeepAlive,
            Options = new OllamaRequestOptions
            {
                NumCtx = inferenceOpts.NumCtx,
                Temperature = inferenceOpts.Temperature,
                Seed = inferenceOpts.Seed,
            },
            Tools = tools.Select(t => new OllamaToolDefinitionWire
            {
                Type = "function",
                Function = new OllamaToolFunctionWire
                {
                    Name = t.Name,
                    Description = t.Description,
                    Parameters = t.Parameters,
                },
            }).ToList(),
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

        var toolCalls = result.Message?.ToolCalls?
            .Select(tc => new OllamaToolCallResult(tc.Function.Name, tc.Function.Arguments))
            .ToList()
            ?? [];

        return new OllamaChatWithToolsResult(result.Message?.Content, toolCalls);
    }

    /// <summary>
    /// Vision-model text extraction (07-llm-melyebb-integracio C4) — a single non-streamed
    /// request with an inline base64 image, Ollama's native multimodal wire format (the
    /// "images" field on a message). Deliberately never sets format:json (unlike PostChatAsync):
    /// the vision model should return free-text extracted content, not a structured object.
    /// </summary>
    public async Task<(string Content, int InputTokens, int OutputTokens)> PostChatWithImageAsync(
        string model,
        string prompt,
        byte[] imageBytes,
        OllamaInferenceOptions inferenceOpts,
        CancellationToken ct = default)
    {
        var request = new OllamaChatRequest
        {
            Model = model,
            Messages =
            [
                new OllamaMessage { Role = "user", Content = prompt, Images = [Convert.ToBase64String(imageBytes)] },
            ],
            Stream = false,
            Format = null,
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
            throw new AiProviderUnavailableException($"Ollama vision chat request failed: {ex.Message}", ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new AiProviderUnavailableException("Ollama vision chat request timed out.", ex);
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

    private static OllamaMessage ToWireMessage(OllamaChatMessage m) => new()
    {
        Role = m.Role,
        Content = m.Content,
        ToolCalls = m.ToolCalls?.Select(tc => new OllamaToolCallWire
        {
            Function = new OllamaToolCallFunctionWire { Name = tc.ToolName, Arguments = tc.Arguments },
        }).ToList(),
    };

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

        [JsonPropertyName("tools")]
        public List<OllamaToolDefinitionWire>? Tools { get; set; }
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

        [JsonPropertyName("tool_calls")]
        public List<OllamaToolCallWire>? ToolCalls { get; set; }

        /// <summary>Base64-encoded image bytes, no data-URI prefix (07-llm-melyebb-integracio
        /// C4) — Ollama's native multimodal wire format. Null on every non-vision call, so
        /// JsonIgnoreCondition.WhenWritingNull (see JsonOptions) omits the field entirely.</summary>
        [JsonPropertyName("images")]
        public List<string>? Images { get; set; }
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

    private sealed class OllamaToolDefinitionWire
    {
        [JsonPropertyName("type")]
        public string Type { get; set; } = "function";

        [JsonPropertyName("function")]
        public OllamaToolFunctionWire Function { get; set; } = new();
    }

    private sealed class OllamaToolFunctionWire
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("description")]
        public string Description { get; set; } = string.Empty;

        [JsonPropertyName("parameters")]
        public JsonElement Parameters { get; set; }
    }

    private sealed class OllamaToolCallWire
    {
        [JsonPropertyName("function")]
        public OllamaToolCallFunctionWire Function { get; set; } = new();
    }

    private sealed class OllamaToolCallFunctionWire
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("arguments")]
        public JsonElement Arguments { get; set; }
    }
}

/// <summary>One message in a native tool-calling conversation (07-llm-melyebb-integracio C1).
/// <paramref name="ToolCalls"/> is set on assistant messages that requested tool(s); role "tool"
/// messages carry the tool's result JSON as <paramref name="Content"/>.</summary>
public sealed record OllamaChatMessage(string Role, string Content, IReadOnlyList<OllamaToolCallResult>? ToolCalls = null);

/// <summary>A tool the model may call — generic (name/description/JSON-Schema), not coupled to
/// any specific tool abstraction; the caller maps its own tool catalog into this shape.</summary>
public sealed record OllamaToolDefinition(string Name, string Description, JsonElement Parameters);

/// <summary>A single tool invocation — <paramref name="Arguments"/> arrive as a parsed
/// JsonElement (Ollama returns tool arguments as a JSON object, not an encoded string).</summary>
public sealed record OllamaToolCallResult(string ToolName, JsonElement Arguments);

/// <summary><paramref name="Content"/> is the assistant's text reply (empty/null when the
/// response is tool_calls only); <paramref name="ToolCalls"/> is empty when the model gave a
/// final answer instead of calling more tools.</summary>
public sealed record OllamaChatWithToolsResult(string? Content, IReadOnlyList<OllamaToolCallResult> ToolCalls);
