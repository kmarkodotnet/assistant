using System.Reflection;
using FamilyOs.Workers.Services;
using FluentAssertions;
using Hangfire;

namespace FamilyOs.Workers.Tests;

/// <summary>
/// 06-ai-minoseg-vegrehajtasi-terv F7 — AiJobExecutor.ExecuteAsync must stay tagged for the
/// dedicated "ai" Hangfire queue (see Program.cs's second AddHangfireServer registration). This
/// is the one place that attribute lives; an accidental removal would silently move every AI job
/// back onto the "default" queue without any other test catching it.
/// </summary>
public sealed class AiJobExecutorQueueTests
{
    [Fact]
    public void ExecuteAsync_IsTaggedForTheAiQueue()
    {
        var method = typeof(AiJobExecutor).GetMethod(nameof(AiJobExecutor.ExecuteAsync));

        var queueAttribute = method!.GetCustomAttribute<QueueAttribute>();

        queueAttribute.Should().NotBeNull();
        queueAttribute!.Queue.Should().Be("ai");
    }
}
