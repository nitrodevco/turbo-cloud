using System.Collections.Immutable;
using Orleans;

namespace Turbo.Primitives.Rooms.Snapshots.Wired.Variables;

/// <summary>
/// Wired context section 11: the room's "Context Menu Item" add-ons a "User clicks context menu"
/// can wait for, each its furni id, its button id and whether it is in a user's menu or a furni's.
/// </summary>
[GenerateSerializer, Immutable]
public record WiredContextMenuItemsContextSnapshot : WiredVariableContextSnapshot
{
    [Id(1)]
    public required ImmutableArray<(int FurniId, string Name, bool ForUsers)> Items { get; init; }
}
