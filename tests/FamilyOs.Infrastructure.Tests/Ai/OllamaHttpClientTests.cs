using System.Net;
using System.Text;
using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Common.Errors;
using FamilyOs.Infrastructure.Ai.Options;
using FamilyOs.Infrastructure.Ai.Providers;
using FluentAssertions;
using Microsoft.Extensions.Options;

namespace FamilyOs.Infrastructure.Tests.Ai;

/// <summary>
/// 06-ai-minoseg-vegrehajtasi-terv F1 — request-shape coverage for the new inference-parameter
/// wiring (num_ctx/temperature/seed/keep_alive/format). Ollama's own default num_ctx is 2048,
/// which silently truncates roughly half of a typical extracted document before the model ever
/// sees it; these tests guard that every request now carries an explicit, task-aware override.
/// </summary>
public sealed class OllamaHttpClientTests
{
    private sealed class CapturingHttpMessageHandler : HttpMessageHandler
    {
        public string? LastRequestBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequestBody = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);

            var response = new
            {
                message = new { role = "assistant", content = "{\"summary\": \"test\"}" },
                prompt_eval_count = 10,
                eval_count = 5,
            };

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(response), Encoding.UTF8, "application/json"),
            };
        }
    }

    /// <summary>Returns a fixed NDJSON body simulating Ollama's <c>stream:true</c> response —
    /// one JSON object per line, content split across several lines, a final line with
    /// <c>done:true</c>. Also captures whether the request itself asked for streaming.</summary>
    private sealed class StreamingHttpMessageHandler : HttpMessageHandler
    {
        public bool? LastRequestStreamFlag { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Content is not null)
            {
                var body = await request.Content.ReadAsStringAsync(cancellationToken);
                using var doc = JsonDocument.Parse(body);
                LastRequestStreamFlag = doc.RootElement.GetProperty("stream").GetBoolean();
            }

            var lines = new[]
            {
                Line("{\"answer\": \""),
                Line("Augusztus 5"),
                Line("-én jár le.\", \"citedSourceIds\": [\"chunk-1\"], \"confidence\": 0.9}"),
                "{\"done\":true}",
            };
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(string.Join('\n', lines) + '\n', Encoding.UTF8, "application/x-ndjson"),
            };
        }

        private static string Line(string content) =>
            JsonSerializer.Serialize(new { message = new { role = "assistant", content }, done = false });
    }

    private sealed class DelayingHttpMessageHandler(TimeSpan delay) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(delay, cancellationToken);
            var response = new { message = new { role = "assistant", content = "{}" } };
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(response), Encoding.UTF8, "application/json"),
            };
        }
    }

    private static (OllamaHttpClient Client, CapturingHttpMessageHandler Handler) CreateClient()
    {
        var handler = new CapturingHttpMessageHandler();
        var httpClient = new HttpClient(handler);
        var options = Options.Create(new OllamaOptions
        {
            BaseUrl = "http://ollama:11434",
            DefaultModel = "llama3.2:3b",
            TimeoutSeconds = 10,
        });
        return (new OllamaHttpClient(httpClient, options, new OllamaConcurrencyGate(options)), handler);
    }

    [Fact]
    public async Task PostChatAsync_JsonModeTrue_RequestContainsFormatOptionsAndKeepAlive()
    {
        var (client, handler) = CreateClient();
        var opts = new OllamaInferenceOptions { NumCtx = 8192, Temperature = 0.1, Seed = 42, KeepAlive = "30m", JsonMode = true };

        await client.PostChatAsync("llama3.2:3b", "system", "user", opts);

        using var doc = JsonDocument.Parse(handler.LastRequestBody!);
        var root = doc.RootElement;
        root.GetProperty("format").GetString().Should().Be("json");
        root.GetProperty("keep_alive").GetString().Should().Be("30m");
        var options = root.GetProperty("options");
        options.GetProperty("num_ctx").GetInt32().Should().Be(8192);
        options.GetProperty("temperature").GetDouble().Should().Be(0.1);
        options.GetProperty("seed").GetInt32().Should().Be(42);
    }

    [Fact]
    public async Task PostChatAsync_JsonModeFalse_RequestHasNoFormatField()
    {
        var (client, handler) = CreateClient();
        var opts = new OllamaInferenceOptions { JsonMode = false };

        await client.PostChatAsync("llama3.2:3b", "system", "user", opts);

        using var doc = JsonDocument.Parse(handler.LastRequestBody!);
        doc.RootElement.TryGetProperty("format", out _).Should().BeFalse();
    }

    [Fact]
    public async Task PostChatAsync_SeedNull_OmittedFromRequest()
    {
        var (client, handler) = CreateClient();
        var opts = new OllamaInferenceOptions { Seed = null };

        await client.PostChatAsync("llama3.2:3b", "system", "user", opts);

        using var doc = JsonDocument.Parse(handler.LastRequestBody!);
        doc.RootElement.GetProperty("options").TryGetProperty("seed", out _).Should().BeFalse();
    }

    [Fact]
    public async Task CompleteAsync_UnknownPromptId_UsesDefaults()
    {
        var (client, handler) = CreateClient();
        var options = Options.Create(new OllamaOptions
        {
            BaseUrl = "http://ollama:11434",
            DefaultModel = "llama3.2:3b",
            Defaults = new OllamaInferenceOptions { NumCtx = 8192 },
            Tasks = new Dictionary<string, OllamaInferenceOptions>
            {
                ["extract-deadlines"] = new() { NumCtx = 4096 },
            },
        });
        var provider = new OllamaAiProvider(client, options);

        await provider.CompleteAsync(new AiPrompt("sys", "user", "some-unmapped-prompt.v1.txt", "v1"));

        using var doc = JsonDocument.Parse(handler.LastRequestBody!);
        doc.RootElement.GetProperty("options").GetProperty("num_ctx").GetInt32().Should().Be(8192);
    }

    [Fact]
    public async Task CompleteAsync_KnownPromptId_UsesTaskOverride_NormalizingVersionAndExtension()
    {
        var (client, handler) = CreateClient();
        var options = Options.Create(new OllamaOptions
        {
            BaseUrl = "http://ollama:11434",
            DefaultModel = "llama3.2:3b",
            Defaults = new OllamaInferenceOptions { NumCtx = 8192 },
            Tasks = new Dictionary<string, OllamaInferenceOptions>
            {
                ["extract-deadlines"] = new() { NumCtx = 4096 },
            },
        });
        var provider = new OllamaAiProvider(client, options);

        await provider.CompleteAsync(new AiPrompt("sys", "user", "extract-deadlines.v1.txt", "v1"));

        using var doc = JsonDocument.Parse(handler.LastRequestBody!);
        doc.RootElement.GetProperty("options").GetProperty("num_ctx").GetInt32().Should().Be(4096);
    }

    /// <summary>06-ai-minoseg-vegrehajtasi-terv F6 — per-task model override, same resolution
    /// mechanism (keyed by normalized PromptId) as the other inference params.</summary>
    [Fact]
    public async Task CompleteAsync_UnknownPromptId_UsesDefaultModel()
    {
        var (client, handler) = CreateClient();
        var options = Options.Create(new OllamaOptions
        {
            BaseUrl = "http://ollama:11434",
            DefaultModel = "llama3.2:3b",
            Tasks = new Dictionary<string, OllamaInferenceOptions>
            {
                ["extract-deadlines"] = new() { Model = "gpt-oss:20b" },
            },
        });
        var provider = new OllamaAiProvider(client, options);

        var completion = await provider.CompleteAsync(new AiPrompt("sys", "user", "some-unmapped-prompt.v1.txt", "v1"));

        using var doc = JsonDocument.Parse(handler.LastRequestBody!);
        doc.RootElement.GetProperty("model").GetString().Should().Be("llama3.2:3b");
        completion.ModelName.Should().Be("llama3.2:3b");
    }

    [Fact]
    public async Task CompleteAsync_KnownPromptIdWithModelOverride_UsesTaskModel()
    {
        var (client, handler) = CreateClient();
        var options = Options.Create(new OllamaOptions
        {
            BaseUrl = "http://ollama:11434",
            DefaultModel = "llama3.2:3b",
            Tasks = new Dictionary<string, OllamaInferenceOptions>
            {
                ["extract-deadlines"] = new() { Model = "gpt-oss:20b" },
            },
        });
        var provider = new OllamaAiProvider(client, options);

        var completion = await provider.CompleteAsync(new AiPrompt("sys", "user", "extract-deadlines.v2.txt", "v2"));

        using var doc = JsonDocument.Parse(handler.LastRequestBody!);
        doc.RootElement.GetProperty("model").GetString().Should().Be("gpt-oss:20b");
        completion.ModelName.Should().Be("gpt-oss:20b");
    }

    [Fact]
    public async Task CompleteAsync_KnownPromptIdWithoutModelOverride_FallsBackToDefaultModel()
    {
        var (client, handler) = CreateClient();
        var options = Options.Create(new OllamaOptions
        {
            BaseUrl = "http://ollama:11434",
            DefaultModel = "llama3.2:3b",
            Tasks = new Dictionary<string, OllamaInferenceOptions>
            {
                // No Model set here — override applies to NumCtx only, model should still fall
                // back to DefaultModel rather than silently becoming null.
                ["extract-deadlines"] = new() { NumCtx = 4096 },
            },
        });
        var provider = new OllamaAiProvider(client, options);

        var completion = await provider.CompleteAsync(new AiPrompt("sys", "user", "extract-deadlines.v1.txt", "v1"));

        using var doc = JsonDocument.Parse(handler.LastRequestBody!);
        doc.RootElement.GetProperty("model").GetString().Should().Be("llama3.2:3b");
        completion.ModelName.Should().Be("llama3.2:3b");
    }

    /// <summary>06-ai-minoseg-vegrehajtasi-terv F7 — per-task timeout override. A slow response
    /// that exceeds the task's own (short) timeout must fail fast rather than waiting out the
    /// global default — summarize on a huge document shouldn't have to wait as long as it takes
    /// classify to notice something is actually stuck.</summary>
    [Fact]
    public async Task PostChatAsync_TaskTimeoutShorterThanResponse_ThrowsBeforeGlobalTimeout()
    {
        var handler = new DelayingHttpMessageHandler(TimeSpan.FromSeconds(5));
        var httpClient = new HttpClient(handler);
        var options = Options.Create(new OllamaOptions { BaseUrl = "http://ollama:11434", TimeoutSeconds = 120 });
        var client = new OllamaHttpClient(httpClient, options, new OllamaConcurrencyGate(options));
        var opts = new OllamaInferenceOptions { TimeoutSeconds = 1 };

        var act = () => client.PostChatAsync("llama3.2:3b", "system", "user", opts);

        await act.Should().ThrowAsync<AiProviderUnavailableException>();
    }

    [Fact]
    public async Task PostChatAsync_NoTaskTimeoutOverride_UsesGlobalTimeoutSeconds()
    {
        var handler = new DelayingHttpMessageHandler(TimeSpan.FromMilliseconds(50));
        var httpClient = new HttpClient(handler);
        var options = Options.Create(new OllamaOptions { BaseUrl = "http://ollama:11434", TimeoutSeconds = 120 });
        var client = new OllamaHttpClient(httpClient, options, new OllamaConcurrencyGate(options));
        var opts = new OllamaInferenceOptions { TimeoutSeconds = null };

        var act = () => client.PostChatAsync("llama3.2:3b", "system", "user", opts);

        await act.Should().NotThrowAsync("the response comes back well within the 120s global default");
    }

    /// <summary>07-llm-melyebb-integracio A2 — streaming request/response shape.</summary>
    [Fact]
    public async Task PostChatStreamAsync_RequestSetsStreamTrue()
    {
        var handler = new StreamingHttpMessageHandler();
        var httpClient = new HttpClient(handler);
        var options = Options.Create(new OllamaOptions { BaseUrl = "http://ollama:11434", TimeoutSeconds = 10 });
        var client = new OllamaHttpClient(httpClient, options, new OllamaConcurrencyGate(options));

        await foreach (var _ in client.PostChatStreamAsync("llama3.2:3b", "system", "user", new OllamaInferenceOptions()))
        {
        }

        handler.LastRequestStreamFlag.Should().BeTrue();
    }

    [Fact]
    public async Task PostChatStreamAsync_ConcatenatedDeltas_ReconstructTheFullRawContent()
    {
        var handler = new StreamingHttpMessageHandler();
        var httpClient = new HttpClient(handler);
        var options = Options.Create(new OllamaOptions { BaseUrl = "http://ollama:11434", TimeoutSeconds = 10 });
        var client = new OllamaHttpClient(httpClient, options, new OllamaConcurrencyGate(options));

        var deltas = new List<string>();
        await foreach (var delta in client.PostChatStreamAsync("llama3.2:3b", "system", "user", new OllamaInferenceOptions()))
        {
            deltas.Add(delta);
        }

        var full = string.Concat(deltas);
        full.Should().Be("{\"answer\": \"Augusztus 5-én jár le.\", \"citedSourceIds\": [\"chunk-1\"], \"confidence\": 0.9}");
    }

    // 07-llm-melyebb-integracio C1 — native tool-calling (PostChatWithToolsAsync)

    private sealed class ToolCallHttpMessageHandler : HttpMessageHandler
    {
        public string? LastRequestBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequestBody = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);

            var response = new
            {
                message = new
                {
                    role = "assistant",
                    content = "",
                    tool_calls = new[]
                    {
                        new { function = new { name = "search_documents", arguments = new { query = "biztosítás" } } },
                    },
                },
                done = true,
            };
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(response), Encoding.UTF8, "application/json"),
            };
        }
    }

    [Fact]
    public async Task PostChatWithToolsAsync_RequestContainsToolDefinitions()
    {
        var handler = new ToolCallHttpMessageHandler();
        var httpClient = new HttpClient(handler);
        var options = Options.Create(new OllamaOptions { BaseUrl = "http://ollama:11434", TimeoutSeconds = 10 });
        var client = new OllamaHttpClient(httpClient, options, new OllamaConcurrencyGate(options));
        var schema = JsonDocument.Parse("""{"type":"object","properties":{"query":{"type":"string"}}}""").RootElement;
        var tools = new List<OllamaToolDefinition> { new("search_documents", "keres a dokumentumok között", schema) };
        var messages = new List<OllamaChatMessage> { new("system", "sys"), new("user", "kérdés") };

        await client.PostChatWithToolsAsync("llama3.2:3b", messages, tools, new OllamaInferenceOptions());

        using var doc = JsonDocument.Parse(handler.LastRequestBody!);
        var toolsEl = doc.RootElement.GetProperty("tools");
        toolsEl.GetArrayLength().Should().Be(1);
        var fn = toolsEl[0].GetProperty("function");
        fn.GetProperty("name").GetString().Should().Be("search_documents");
        fn.GetProperty("description").GetString().Should().Be("keres a dokumentumok között");
        doc.RootElement.TryGetProperty("format", out _).Should().BeFalse(); // never format:json on a tool-calling turn
    }

    [Fact]
    public async Task PostChatWithToolsAsync_ParsesToolCallsFromResponse()
    {
        var handler = new ToolCallHttpMessageHandler();
        var httpClient = new HttpClient(handler);
        var options = Options.Create(new OllamaOptions { BaseUrl = "http://ollama:11434", TimeoutSeconds = 10 });
        var client = new OllamaHttpClient(httpClient, options, new OllamaConcurrencyGate(options));
        var schema = JsonDocument.Parse("{}").RootElement;
        var tools = new List<OllamaToolDefinition> { new("search_documents", "d", schema) };
        var messages = new List<OllamaChatMessage> { new("user", "kérdés") };

        var result = await client.PostChatWithToolsAsync("llama3.2:3b", messages, tools, new OllamaInferenceOptions());

        result.ToolCalls.Should().HaveCount(1);
        result.ToolCalls[0].ToolName.Should().Be("search_documents");
        result.ToolCalls[0].Arguments.GetProperty("query").GetString().Should().Be("biztosítás");
    }

    // 07-llm-melyebb-integracio C4 — vision-model text extraction (PostChatWithImageAsync)

    [Fact]
    public async Task PostChatWithImageAsync_EncodesImageBytesAsBase64UnderImagesArray()
    {
        var (client, handler) = CreateClient();
        var imageBytes = new byte[] { 1, 2, 3, 4, 5 };

        await client.PostChatWithImageAsync("qwen3-vl:30b", "olvasd ki a szöveget", imageBytes, new OllamaInferenceOptions());

        using var doc = JsonDocument.Parse(handler.LastRequestBody!);
        var messages = doc.RootElement.GetProperty("messages");
        messages.GetArrayLength().Should().Be(1);
        var images = messages[0].GetProperty("images");
        images.GetArrayLength().Should().Be(1);
        images[0].GetString().Should().Be(Convert.ToBase64String(imageBytes));
    }

    [Fact]
    public async Task PostChatWithImageAsync_NeverSetsFormatJson()
    {
        // Vision extraction wants free text, never a structured object — unlike PostChatAsync
        // with JsonMode:true, format:json must never appear here regardless of inferenceOpts.
        var (client, handler) = CreateClient();

        await client.PostChatWithImageAsync(
            "qwen3-vl:30b", "prompt", [1, 2, 3], new OllamaInferenceOptions { JsonMode = true });

        using var doc = JsonDocument.Parse(handler.LastRequestBody!);
        doc.RootElement.TryGetProperty("format", out _).Should().BeFalse();
    }

    [Fact]
    public async Task PostChatWithImageAsync_ReturnsMessageContentFromResponse()
    {
        var (client, _) = CreateClient(); // CapturingHttpMessageHandler returns content = "{\"summary\": \"test\"}"

        var (content, _, _) = await client.PostChatWithImageAsync(
            "qwen3-vl:30b", "prompt", [1, 2, 3], new OllamaInferenceOptions());

        content.Should().Be("{\"summary\": \"test\"}");
    }
}
