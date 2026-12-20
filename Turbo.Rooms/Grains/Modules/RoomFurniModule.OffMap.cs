using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Object.Furniture.Floor;

namespace Turbo.Rooms.Grains.Modules;

/// <summary>
/// Off-map items (<see cref="RoomOffMapItems"/>): floor items the room makes from a definition
/// and stands on a stack that is no tile. Their ids are negative, which no row, temporary furni
/// or Builders Club furni has, and no packet handler takes. Nothing here saves one: whoever adds
/// them keeps what they are.
/// </summary>
public sealed partial class RoomFurniModule
{
    public int OffMapItemCount => State.OffMapItems.Count;

    public bool IsOffMap(RoomObjectId itemId) => State.OffMapItems.ContainsKey(itemId);

    /// <summary>
    /// Makes an item of <paramref name="definition"/> and stands it on the off-map stack
    /// <paramref name="stackId"/>, above what is there, with its logic attached. Its id is
    /// <paramref name="itemId"/> when one is given (an item being put back as it was), else the
    /// first free one. Null when the stack id names a tile, the id is taken or not negative, or
    /// the definition names no logic.
    /// </summary>
    public async Task<IRoomFloorItem?> AddOffMapItemAsync(
        int stackId,
        FurnitureDefinitionSnapshot definition,
        PlayerId ownerId,
        RoomObjectId? itemId,
        string? extraData,
        CancellationToken ct
    )
    {
        if (!RoomOffMapItems.IsStackId(stackId))
            return null;

        var objectId = itemId ?? NextOffMapItemId();

        if (objectId.Value >= 0 || HasItem(objectId))
            return null;

        var item = _roomGrain._itemsLoader.CreateFloorItem(objectId, ownerId, definition);

        item.SetExtraData(extraData);
        // The order of a stack is its items' heights, on the map and off it.
        item.SetPositionZ(Altitude.FromInt(State.OffMapItems.OnStack(stackId).Count));

        if (
            string.IsNullOrWhiteSpace(definition.LogicName)
            || _roomGrain._logicProvider.CreateLogicInstance(
                definition.LogicName,
                new OffMapFloorItemContext(_roomGrain, item, stackId)
            )
                is not { } logic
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

    private RoomObjectId NextOffMapItemId()
    {
        var used = State.OffMapItems.Items.Select(x => x.ObjectId.Value).ToHashSet();
        var objectId = -1;

        while (used.Contains(objectId))
            objectId--;

        return objectId;
    }
}
