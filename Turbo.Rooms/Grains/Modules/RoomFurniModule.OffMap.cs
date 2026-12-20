using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Rooms.Object.Furniture.Floor;

namespace Turbo.Rooms.Grains.Modules;

/// <summary>
/// Off-map items (<see cref="RoomOffMapItems"/>): floor items the room makes from a definition
/// and stands on a stack that is no tile. Their ids come from a band of their own
/// (<see cref="FurniIdBands.IsVirtual"/>), which no row, temporary furni or Builders Club furni
/// has. Nothing here saves one: whoever adds
/// them keeps what they are (virtual wired does, <c>RoomWiredSystem.Virtual.cs</c>).
/// </summary>
public sealed partial class RoomFurniModule
{
    public int OffMapItemCount => State.OffMapItems.Count;

    public bool IsOffMap(RoomObjectId itemId) => State.OffMapItems.ContainsKey(itemId);

    /// <summary>The off-map stack an item stands on; null for an item that is on the map.</summary>
    public int? OffMapStackOf(RoomObjectId itemId) => State.OffMapItems.StackOf(itemId);

    /// <summary>The off-map stacks something stands on.</summary>
    public IEnumerable<int> OffMapStackIds => State.OffMapItems.StackIds;

    /// <summary>
    /// Makes an item of <paramref name="definition"/> and stands it on the off-map stack
    /// <paramref name="stackId"/>, at <paramref name="position"/> or above what is there, with
    /// its logic attached. Its id is
    /// <paramref name="itemId"/> when one is given (an item being put back as it was), else the
    /// first free one. Null when the stack id names a tile, the id is taken or outside the band,
    /// the band is full, the definition names no logic, or <paramref name="accepts"/> turns
    /// the logic down (it is asked before the logic is attached).
    /// </summary>
    public async Task<IRoomFloorItem?> AddOffMapItemAsync(
        int stackId,
        FurnitureDefinitionSnapshot definition,
        PlayerId ownerId,
        RoomObjectId? itemId,
        string? extraData,
        int? position,
        Func<IRoomObjectLogic, bool>? accepts,
        CancellationToken ct
    )
    {
        if (!RoomOffMapItems.IsStackId(stackId))
            return null;

        if ((itemId ?? NextOffMapItemId()) is not { } objectId)
            return null;

        if (!FurniIdBands.IsVirtual(objectId.Value) || HasItemAnywhere(objectId))
            return null;

        var item = _roomGrain._itemsLoader.CreateFloorItem(objectId, ownerId, definition);

        item.SetExtraData(extraData);
        RoomOffMapItems.SetPosition(item, position ?? State.OffMapItems.NextPositionOn(stackId));

        if (
            string.IsNullOrWhiteSpace(definition.LogicName)
            || _roomGrain._logicProvider.CreateLogicInstance(
                definition.LogicName,
                new OffMapFloorItemContext(_roomGrain, item, stackId)
            )
                is not { } logic
            || accepts?.Invoke(logic) == false
        )
            return null;

        item.SetLogic(logic);

        if (!State.OffMapItems.TryAdd(stackId, item))
            return null;

        try
        {
            await logic.OnAttachAsync(ct);
        }
        catch
        {
            State.OffMapItems.Remove(objectId);

            throw;
        }

        return item;
    }

    /// <summary>Takes an off-map item out of the room. False for an item that is not one.</summary>
    public async Task<bool> RemoveOffMapItemAsync(RoomObjectId itemId, CancellationToken ct)
    {
        if (!State.OffMapItems.TryGetValue(itemId, out var item))
            return false;

        try
        {
            await item.Logic.OnDetachAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning(
                ex,
                "Off-map item {ItemId} of room {RoomId} failed to detach",
                itemId,
                _roomGrain.RoomId
            );
        }

        TimerSystem.Cancel(itemId);
        State.OffMapItems.Remove(itemId);

        return true;
    }

    /// <summary>
    /// Stands an off-map item at a place of an off-map stack, its own or another, and tells its
    /// logic it moved. False for an item that is not one, or a stack id that names a tile.
    /// </summary>
    public async Task<bool> MoveOffMapItemAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        int stackId,
        int position,
        CancellationToken ct
    )
    {
        if (
            !State.OffMapItems.TryGetValue(itemId, out var item)
            || State.OffMapItems.StackOf(itemId) is not { } prevStackId
            || !State.OffMapItems.Move(itemId, stackId, position)
        )
            return false;

        await item.Logic.OnMoveAsync(ctx, prevStackId, ct);

        return true;
    }

    private RoomObjectId? NextOffMapItemId()
    {
        var used = State.OffMapItems.Items.Select(x => x.ObjectId.Value).ToHashSet();

        for (
            var objectId = FurniIdBands.VirtualMin;
            objectId <= FurniIdBands.VirtualMax;
            objectId++
        )
        {
            if (!used.Contains(objectId))
                return (RoomObjectId)objectId;
        }

        return null;
    }
}
