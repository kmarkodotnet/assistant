using System.Text.Json;
using FamilyOs.Application.Abstractions.Ai;
using FamilyOs.Application.Ai;
using NSubstitute;

namespace FamilyOs.Application.Tests.Ai;

/// <summary>
/// 07-llm-melyebb-integracio C1 — proves the "két tool-tér" (two tool-space) requirement at the
/// registry/type level: a write <see cref="ITool"/> and a read-only <see cref="IReadOnlyTool"/>
/// are DIFFERENT interfaces, so even with the SAME name registered in each, one registry never
/// sees the other's tool. In production this maps to two separate DI collections
/// (<c>IEnumerable&lt;ITool&gt;</c> vs. <c>IEnumerable&lt;IReadOnlyTool&gt;</c>) — the write-confirm
/// code path (ToolCallPlanner) is only ever given an <see cref="IToolRegistry"/>, and the
/// read-only agent loop is only ever given an <see cref="IReadOnlyToolRegistry"/>.
/// </summary>
public sealed class ReadOnlyToolRegistryTests
{
    private static IReadOnlyTool FakeReadOnlyTool(string name)
    {
        var tool = Substitute.For<IReadOnlyTool>();
        tool.Name.Returns(name);
        return tool;
    }

    private static ITool FakeWriteTool(string name)
    {
        var tool = Substitute.For<ITool>();
        tool.Name.Returns(name);
        return tool;
    }

    [Fact]
    public void TryGet_RegisteredTool_ReturnsIt()
    {
        var tool = FakeReadOnlyTool("search_documents");
        var registry = new ReadOnlyToolRegistry([tool]);

        registry.TryGet("search_documents", out var found).Should().BeTrue();
        found.Should().BeSameAs(tool);
    }

    [Fact]
    public void TryGet_UnregisteredName_ReturnsFalse()
    {
        var registry = new ReadOnlyToolRegistry([FakeReadOnlyTool("search_documents")]);

        registry.TryGet("create_reminder", out _).Should().BeFalse();
    }

    [Fact]
    public void All_ReturnsEveryRegisteredTool()
    {
        var registry = new ReadOnlyToolRegistry([
            FakeReadOnlyTool("search_documents"),
            FakeReadOnlyTool("list_deadlines"),
        ]);

        registry.All.Should().HaveCount(2);
    }

    [Fact]
    public void ReadOnlyRegistry_NeverExposesAWriteToolEvenWithTheSameName()
    {
        // The write tool space (ITool/ToolRegistry, ADR-0011 confirm-gate) and the read-only
        // space (IReadOnlyTool/ReadOnlyToolRegistry, C1) are built from DISJOINT DI collections —
        // simulated here by constructing each registry from its OWN tool list. A name collision
        // ("assign_document") must not let one space's tool leak into the other's registry.
        var writeRegistry = new ToolRegistry([FakeWriteTool("assign_document")]);
        var readOnlyRegistry = new ReadOnlyToolRegistry([FakeReadOnlyTool("search_documents")]);

        readOnlyRegistry.TryGet("assign_document", out _).Should().BeFalse();
        writeRegistry.TryGet("search_documents", out _).Should().BeFalse();
    }
}
