using System.Collections.Immutable;
using Orleans;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms.Snapshots.Wired;

namespace Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;

/// <summary>The menu the room's "Context Menu Item" add-ons give a furni the user clicked.</summary>
[GenerateSerializer, Immutable]
public sealed record WiredFurniContextMenuMessageComposer : IComposer
{
    /// <summary>The furni as wired names it to the client: a wall item by its negative id.</summary>
    [Id(0)]
    public required int FurniId { get; init; }

    [Id(1)]
    public required ImmutableArray<WiredContextMenuOptionSnapshot> Options { get; init; }
}
