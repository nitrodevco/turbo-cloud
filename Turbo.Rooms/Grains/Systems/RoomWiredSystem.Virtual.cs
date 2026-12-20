using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Logging;
using Turbo.Primitives;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Snapshots.Wired;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired;

namespace Turbo.Rooms.Grains.Systems;

/// <summary>
/// Virtual wired: boxes that run in the room without a furni being placed. Each is an off-map
/// item (<see cref="RoomOffMapItems"/>) whose logic is the box, and the boxes of one off-map
/// stack form a wired stack as the boxes on one tile do. Everything else is the same code: a
/// virtual box is described to its editor (<see cref="GetBoxSnapshotAsync(RoomObjectId, CancellationToken)"/>),
/// saved (<see cref="ApplyUpdateAsync"/>), run and charged as a placed one is, and a placed box
/// may pick a virtual furni (an antenna) by its id. It flashes for nobody: no client holds it.
/// </summary>
public sealed partial class RoomWiredSystem
{
    /// <summary>The virtual boxes of the room, by the stack each stands on.</summary>
    public IEnumerable<(int StackId, IRoomFloorItem Item)> VirtualItems =>
        State.OffMapItems.StackIds.SelectMany(stackId =>
            State.OffMapItems.OnStack(stackId).Select(item => (stackId, item))
        );

    /// <summary>
    /// Adds a virtual item of <paramref name="definition"/> to the virtual stack
    /// <paramref name="stackId"/> (a negative id), after the ones it holds. The definition's logic
    /// is a wired box or a furni wired picks (an antenna, a Link). Null when the room refuses it
    /// (<see cref="RoomFurniModule.AddOffMapItemAsync"/>).
    /// </summary>
    /// <exception cref="TurboException">The room holds its share of virtual items.</exception>
    public async Task<IRoomFloorItem?> AddVirtualItemAsync(
        int stackId,
        FurnitureDefinitionSnapshot definition,
        PlayerId ownerId,
        CancellationToken ct,
        RoomObjectId? itemId = null,
        string? extraData = null,
        int? position = null,
        bool loading = false
    )
    {
        if (FurniModule.OffMapItemCount >= WiredConfig.MaxVirtualItems)
            throw new TurboException(TurboErrorCodeEnum.WiredFloorItemLimitReached);

        var item = await FurniModule.AddOffMapItemAsync(
            stackId,
            definition,
            ownerId,
            itemId,
            extraData,
            position,
            IsVirtualWiredLogic,
            ct
        );

        if (item is null)
            return null;

        item.SetAction(objectId => State.DirtyVirtualWiredItemIds.Add(objectId));

        // One put back as the room stored it is not a change.
        if (!loading)
        {
            State.RemovedVirtualWiredItemIds.Remove(item.ObjectId);
            State.DirtyVirtualWiredItemIds.Add(item.ObjectId);
        }

        return item;
    }

    // What may stand on a virtual stack: a wired box, and the furni wired picks for what it is
    // rather than where it stands, a Link and a listed antenna.
    private bool IsVirtualWiredLogic(IRoomObjectLogic logic) =>
        logic is IWiredBox or FurnitureWiredLinkLogic
        || logic.Context.RoomObject is IRoomItem item
            && WiredConfig.AntennaLogicNames.Any(name =>
                string.Equals(name, item.Definition.Name, StringComparison.OrdinalIgnoreCase)
                || string.Equals(
                    name,
                    item.Definition.LogicName,
                    StringComparison.OrdinalIgnoreCase
                )
            );

    /// <summary>The id of a virtual stack nothing stands on yet.</summary>
    public int NextVirtualStackId()
    {
        var used = FurniModule.OffMapStackIds.ToHashSet();
        var stackId = -1;

        while (used.Contains(stackId))
            stackId--;

        return stackId;
    }

    /// <summary>
    /// Stands a virtual item at a place of a virtual stack, its own or another; both stacks are
    /// compiled again. False for an item that is not one.
    /// </summary>
    public async Task<bool> MoveVirtualItemAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        int stackId,
        int position,
        CancellationToken ct
    )
    {
        if (!await FurniModule.MoveOffMapItemAsync(ctx, itemId, stackId, position, ct))
            return false;

        State.DirtyVirtualWiredItemIds.Add(itemId);

        return true;
    }

    /// <summary>
    /// Takes a virtual item out of the room for good, as a pickup does a placed one: a box's
    /// variables and a Link's connection go with it. False for an item that is not one.
    /// </summary>
    public async Task<bool> RemoveVirtualItemAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        CancellationToken ct
    )
    {
        if (
            !FurniModule.TryGetFloorItemAnywhere(itemId, out var item)
            || !FurniModule.IsOffMap(itemId)
        )
            return false;

        item.SetAction(null);

        try
        {
            await item.Logic.OnPickupAsync(ctx, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning(
                ex,
                "Virtual wired item {ItemId} of room {RoomId} failed its pickup",
                itemId,
                _roomGrain.RoomId
            );
        }

        if (!await FurniModule.RemoveOffMapItemAsync(itemId, ct))
            return false;

        ForgetFurniValues(itemId);
        _virtualActivations.Remove(itemId);
        State.DirtyVirtualWiredItemIds.Remove(itemId);
        State.RemovedVirtualWiredItemIds.Add(itemId);

        return true;
    }

    /// <summary>
    /// Every wired stack of the room with its boxes: the tiles a box stands on, then the virtual
    /// stacks with all they hold.
    /// </summary>
    public ImmutableArray<WiredStackSnapshot> GetStackSnapshots()
    {
        var stacks = ImmutableArray.CreateBuilder<WiredStackSnapshot>();
        var placed = FurniModule
            .Items.OfType<IRoomFloorItem>()
            .Where(x => x.Logic is IWiredBox)
            .GroupBy(x => MapModule.ToIdx(x.X, x.Y))
            .OrderBy(x => x.Key);

        foreach (var tile in placed)
        {
            var first = tile.First();

            stacks.Add(
                new WiredStackSnapshot
                {
                    StackId = tile.Key,
                    IsVirtual = false,
                    X = first.X,
                    Y = first.Y,
                    Items = [.. tile.OrderBy(x => x.Z.Value).Select(ToStackItem)],
                }
            );
        }

        foreach (var stackId in FurniModule.OffMapStackIds.OrderDescending())
        {
            stacks.Add(
                new WiredStackSnapshot
                {
                    StackId = stackId,
                    IsVirtual = true,
                    X = -1,
                    Y = -1,
                    Items = [.. FurniModule.GetFloorItemsOnTile(stackId).Select(ToStackItem)],
                }
            );
        }

        return stacks.ToImmutable();
    }

    private static WiredStackItemSnapshot ToStackItem(IRoomFloorItem item) =>
        new()
        {
            ItemId = item.ObjectId.Value,
            DefinitionId = item.Definition.Id,
            Position = RoomOffMapItems.PositionOf(item),
            WiredType = (item.Logic as IWiredBox)?.WiredType ?? WiredType.None,
            WiredCode = (item.Logic as IWiredBox)?.WiredCode ?? 0,
        };

    /// <summary>A virtual item as it is stored.</summary>
    public VirtualWiredItemSnapshot? GetVirtualItemSnapshot(RoomObjectId itemId) =>
        FurniModule.TryGetFloorItemAnywhere(itemId, out var item)
        && FurniModule.OffMapStackOf(itemId) is { } stackId
            ? ToSnapshot(item, stackId)
            : null;

    private static VirtualWiredItemSnapshot ToSnapshot(IRoomFloorItem item, int stackId) =>
        new()
        {
            ItemId = item.ObjectId.Value,
            StackId = stackId,
            Position = RoomOffMapItems.PositionOf(item),
            DefinitionId = item.Definition.Id,
            OwnerId = item.OwnerId,
            ExtraData = item.ExtraData.GetJsonString(),
        };

    /// <summary>
    /// Reads the room's virtual items back, once, each stack's in its order. One whose
    /// definition the hotel no longer has, or that fails to come in, is logged and left out;
    /// its row stays.
    /// </summary>
    internal async Task EnsureVirtualItemsLoadedAsync(CancellationToken ct)
    {
        if (State.IsVirtualWiredLoaded)
            return;

        var stored = await GrainFactory
            .GetRoomPersistenceGrain(_roomGrain.RoomId)
            .LoadVirtualWiredItemsAsync(ct)
            ?? [];

        foreach (var snapshot in stored)
        {
            try
            {
                if (
                    _roomGrain._definitionProvider.TryGetDefinition(snapshot.DefinitionId)
                        is not { } definition
                    || await AddVirtualItemAsync(
                        snapshot.StackId,
                        definition,
                        snapshot.OwnerId,
                        ct,
                        snapshot.ItemId,
                        snapshot.ExtraData,
                        snapshot.Position,
                        loading: true
                    )
                        is null
                )
                    Logger.LogWarning(
                        "Left out virtual wired item {ItemId} of room {RoomId}: definition {DefinitionId}",
                        snapshot.ItemId,
                        _roomGrain.RoomId,
                        snapshot.DefinitionId
                    );
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Logger.LogWarning(
                    ex,
                    "Virtual wired item {ItemId} of room {RoomId} failed to come in",
                    snapshot.ItemId,
                    _roomGrain.RoomId
                );
            }
        }

        State.IsVirtualWiredLoaded = true;
    }

    /// <summary>
    /// What changed among the virtual items since this was last asked, for the persistence
    /// grain: the changed ones as they are now, and the ids of the removed ones.
    /// </summary>
    internal (
        List<VirtualWiredItemSnapshot> Saved,
        List<int> RemovedItemIds
    ) TakeVirtualItemChanges()
    {
        var saved = new List<VirtualWiredItemSnapshot>(State.DirtyVirtualWiredItemIds.Count);

        foreach (var itemId in State.DirtyVirtualWiredItemIds)
        {
            if (
                State.OffMapItems.TryGetValue(itemId, out var item)
                && State.OffMapItems.StackOf(itemId) is { } stackId
            )
                saved.Add(ToSnapshot(item, stackId));
        }

        List<int> removed = [.. State.RemovedVirtualWiredItemIds.Select(x => x.Value)];

        State.DirtyVirtualWiredItemIds.Clear();
        State.RemovedVirtualWiredItemIds.Clear();

        return (saved, removed);
    }
}
