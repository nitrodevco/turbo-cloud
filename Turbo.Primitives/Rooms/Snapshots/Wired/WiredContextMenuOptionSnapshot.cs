using Orleans;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Rooms.Snapshots.Wired;

/// <summary>
/// One button a "Context Menu Item" add-on puts in a furni's or a user's menu, as one viewer
/// sees it: hidden ones are left out, one that cannot be pressed is sent disabled.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record WiredContextMenuOptionSnapshot
{
    /// <summary>The add-on's furni id, which the client sends back when the button is pressed.</summary>
    [Id(0)]
    public required RoomObjectId OptionId { get; init; }

    [Id(1)]
    public required string Name { get; init; }

    [Id(2)]
    public required bool Enabled { get; init; }
}
