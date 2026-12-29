using System.Diagnostics.CodeAnalysis;
using FamilyOs.Application.Abstractions.Ai;

namespace FamilyOs.Application.Ai;

public sealed class ReadOnlyToolRegistry : IReadOnlyToolRegistry
{
    private readonly Dictionary<string, IReadOnlyTool> _byName;

    public ReadOnlyToolRegistry(IEnumerable<IReadOnlyTool> tools)
    {
        All = tools.ToList();
        _byName = All.ToDictionary(t => t.Name, StringComparer.Ordinal);
    }

    public IReadOnlyList<IReadOnlyTool> All { get; }

    public bool TryGet(string name, [MaybeNullWhen(false)] out IReadOnlyTool tool) => _byName.TryGetValue(name, out tool);
}
