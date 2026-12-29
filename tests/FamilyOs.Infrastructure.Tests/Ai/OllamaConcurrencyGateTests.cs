using FamilyOs.Infrastructure.Ai.Options;
using FamilyOs.Infrastructure.Ai.Providers;
using FluentAssertions;
using Microsoft.Extensions.Options;

namespace FamilyOs.Infrastructure.Tests.Ai;

/// <summary>
/// 06-ai-minoseg-vegrehajtasi-terv F7 — the concurrency gate is the only thing standing between a
/// burst of parallel document uploads and an overloaded local Ollama instance; these tests prove
/// it actually caps concurrent access rather than just existing as an unused wrapper.
/// </summary>
public sealed class OllamaConcurrencyGateTests
{
    [Fact]
    public async Task AcquireAsync_MoreCallersThanLimit_BlocksExcessUntilReleased()
    {
        var gate = new OllamaConcurrencyGate(Options.Create(new OllamaOptions { MaxConcurrentRequests = 2 }));

        var lease1 = await gate.AcquireAsync(CancellationToken.None);
        var lease2 = await gate.AcquireAsync(CancellationToken.None);

        var thirdAcquireTask = gate.AcquireAsync(CancellationToken.None);
        await Task.Delay(50);
        thirdAcquireTask.IsCompleted.Should().BeFalse("the gate is already at its limit of 2");

        lease1.Dispose();
        var lease3 = await thirdAcquireTask.WaitAsync(TimeSpan.FromSeconds(5));
        lease3.Should().NotBeNull();

        lease2.Dispose();
        lease3.Dispose();
    }

    [Fact]
    public async Task AcquireAsync_WithinLimit_DoesNotBlock()
    {
        var gate = new OllamaConcurrencyGate(Options.Create(new OllamaOptions { MaxConcurrentRequests = 3 }));

        var acquireTask = gate.AcquireAsync(CancellationToken.None);
        var lease = await acquireTask.WaitAsync(TimeSpan.FromMilliseconds(500));

        lease.Should().NotBeNull();
        lease.Dispose();
    }

    [Fact]
    public async Task AcquireAsync_ReleasedLease_DisposingTwiceDoesNotOverReleaseSemaphore()
    {
        var gate = new OllamaConcurrencyGate(Options.Create(new OllamaOptions { MaxConcurrentRequests = 1 }));

        var lease = await gate.AcquireAsync(CancellationToken.None);
        lease.Dispose();
        lease.Dispose(); // must not throw SemaphoreFullException from a double release

        var act = async () => await gate.AcquireAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(1));
        await act.Should().NotThrowAsync();
    }

    [Fact]
    public void Constructor_MaxConcurrentRequestsBelowOne_ClampsToOne()
    {
        var act = () => new OllamaConcurrencyGate(Options.Create(new OllamaOptions { MaxConcurrentRequests = 0 }));

        act.Should().NotThrow("SemaphoreSlim rejects an initial count of 0 with maxCount semantics — the gate must clamp defensively");
    }
}
