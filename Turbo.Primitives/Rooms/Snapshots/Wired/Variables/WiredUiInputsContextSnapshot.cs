using System.Collections.Immutable;
using Orleans;

namespace Turbo.Primitives.Rooms.Snapshots.Wired.Variables;

/// <summary>
/// Wired context section 10: the inputs of the room's wired windows a "UI Input received" can
/// wait for, each <c>&lt;window&gt;.&lt;input&gt;</c>.
/// </summary>
[GenerateSerializer, Immutable]
public record WiredUiInputsContextSnapshot : WiredVariableContextSnapshot
{
    [Id(1)]
    public required ImmutableArray<string> InputPaths { get; init; }
}
