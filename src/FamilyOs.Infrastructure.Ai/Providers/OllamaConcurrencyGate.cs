using FamilyOs.Infrastructure.Ai.Options;
using Microsoft.Extensions.Options;

namespace FamilyOs.Infrastructure.Ai.Providers;

/// <summary>
/// Caps concurrent Ollama HTTP requests from this process (06-ai-minoseg-vegrehajtasi-terv F7) —
/// shared by <see cref="OllamaHttpClient"/> (chat/completion) and <see cref="OllamaEmbedder"/>
/// (embeddings), since both hit the same local Ollama instance and an unthrottled burst of either
/// kind can equally overload it. Registered as a singleton so the limit is per-process, not
/// per-request-scope.
/// </summary>
public sealed class OllamaConcurrencyGate : IDisposable
{
    private readonly SemaphoreSlim _semaphore;

    public OllamaConcurrencyGate(IOptions<OllamaOptions> options)
    {
        _semaphore = new SemaphoreSlim(Math.Max(1, options.Value.MaxConcurrentRequests));
    }

    public async Task<IDisposable> AcquireAsync(CancellationToken ct)
    {
        await _semaphore.WaitAsync(ct).ConfigureAwait(false);
        return new Releaser(_semaphore);
    }

    public void Dispose() => _semaphore.Dispose();

    private sealed class Releaser : IDisposable
    {
        private readonly SemaphoreSlim _semaphore;
        private bool _released;

        public Releaser(SemaphoreSlim semaphore) => _semaphore = semaphore;

        public void Dispose()
        {
            if (_released) return;
            _released = true;
            _semaphore.Release();
        }
    }
}
