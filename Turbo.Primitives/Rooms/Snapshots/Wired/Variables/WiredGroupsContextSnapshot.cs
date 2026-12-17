using System.Collections.Immutable;
using Orleans;

namespace Turbo.Primitives.Rooms.Snapshots.Wired.Variables;

/// <summary>Wired context section 9: the groups the box may be saved with, each its id and name.</summary>
[GenerateSerializer, Immutable]
public record WiredGroupsContextSnapshot : WiredVariableContextSnapshot
{
    [Id(1)]
    public required ImmutableArray<(int GroupId, string Name)> Groups { get; init; }
}
