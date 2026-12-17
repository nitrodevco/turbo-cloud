using System.Collections.Immutable;
using Orleans;

namespace Turbo.Primitives.Rooms.Snapshots.Wired.Variables;

/// <summary>Wired context section 13: the avatar effects the box may be saved with.</summary>
[GenerateSerializer, Immutable]
public record WiredEffectsContextSnapshot : WiredVariableContextSnapshot
{
    [Id(1)]
    public required ImmutableArray<int> EffectIds { get; init; }
}
