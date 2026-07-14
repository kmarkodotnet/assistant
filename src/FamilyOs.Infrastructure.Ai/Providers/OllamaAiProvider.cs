using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Common.Errors;
using FamilyOs.Infrastructure.Ai.Options;
using FamilyOs.Infrastructure.Ai.Prompts;
using Microsoft.Extensions.Options;

namespace FamilyOs.Infrastructure.Ai.Providers;

public sealed class OllamaAiProvider : IAiProvider
{
    private readonly OllamaHttpClient _client;
    private readonly OllamaOptions _options;

    public string ProviderName => "ollama";
    public AiCapabilities Capabilities => AiCapabilities.JsonMode;

    public OllamaAiProvider(OllamaHttpClient client, IOptions<OllamaOptions> options)
    {
        _client = client;
        _options = options.Value;
    }

    public async Task<AiCompletion> CompleteAsync(AiPrompt prompt, CancellationToken ct = default)
    {
        var sysPrefix = PromptTemplate.Load(PromptCatalog.SysPrefix);
        var systemPrompt = sysPrefix + "\n" + prompt.SystemPrompt;

        var inferenceOpts = _options.Tasks.TryGetValue(
            OllamaInferenceOptions.NormalizePromptId(prompt.PromptId), out var taskOpts)
            ? taskOpts
            : _options.Defaults;

        var model = inferenceOpts.Model ?? _options.DefaultModel;

        try
        {
            var (content, inputTokens, outputTokens) = await _client.PostChatAsync(
                model,
                systemPrompt,
                prompt.UserPrompt,
                inferenceOpts,
                ct);

            return new AiCompletion(content, inputTokens, outputTokens, model);
        }
        catch (AiProviderUnavailableException)
        {
            throw;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new AiProviderUnavailableException("Ollama request timed out.");
        }
    }
}
