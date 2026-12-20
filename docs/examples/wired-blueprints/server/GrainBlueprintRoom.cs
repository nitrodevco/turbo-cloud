using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Grains;
using Turbo.Primitives.Rooms.Snapshots.Wired;
using Turbo.Primitives.Rooms.Wired;

namespace WiredBlueprints;

/// <summary><see cref="IBlueprintRoom"/> over a room's grain, as one player.</summary>
public sealed class GrainBlueprintRoom(
    IRoomGrain room,
    IFurnitureDefinitionProvider definitions,
    ActionContext player
) : IBlueprintRoom
{
    public static GrainBlueprintRoom For(
        IGrainFactory grains,
        IFurnitureDefinitionProvider definitions,
        RoomId roomId,
        PlayerId playerId
    ) =>
        new(
            grains.GetRoomGrain(roomId),
            definitions,
            ActionContext.CreateForPlayer(playerId, roomId)
        );

    public async Task<IReadOnlyList<WiredStackSnapshot>?> StacksAsync(CancellationToken ct) =>
        await room.GetWiredStacksAsync(player, ct).ConfigureAwait(false) is { } stacks
            ? stacks
            : null;

    public async Task<VirtualWiredItemSnapshot?> AddAsync(string type, CancellationToken ct) =>
        definitions.TryGetDefinitionByName(type) is { } definition
            ? await room.AddVirtualWiredItemAsync(player, 0, definition.Id, null, ct)
                .ConfigureAwait(false)
            : null;

    public Task<bool> MoveAsync(int itemId, int stackId, int position, CancellationToken ct) =>
        room.MoveVirtualWiredItemAsync(player, itemId, stackId, position, ct);

    public Task<bool> RemoveAsync(int itemId, CancellationToken ct) =>
        room.RemoveVirtualWiredItemAsync(player, itemId, ct);

    public Task<WiredDataSnapshot?> BoxAsync(int itemId, CancellationToken ct) =>
        room.GetWiredDataSnapshotByFloorItemIdAsync(player, itemId, ct);

    public Task<WiredSaveResult> WireAsync(
        int itemId,
        WiredBoxWiringSnapshot wiring,
        CancellationToken ct
    ) => room.ApplyWiredWiringAsync(player, itemId, wiring, ct);

    public async Task<IReadOnlyList<WiredActivitySnapshot>?> ActivityAsync(CancellationToken ct) =>
        await room.GetVirtualWiredActivityAsync(player, ct).ConfigureAwait(false) is { } activity
            ? activity
            : null;

    public Task<bool> TestAsync(int itemId, CancellationToken ct) =>
        room.TestWiredTriggerAsync(player, itemId, ct);
}
