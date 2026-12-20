using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Logging;
using Turbo.Primitives;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Grains.Modules;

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
        string? extraData = null
    )
    {
        if (FurniModule.OffMapItemCount >= WiredConfig.MaxVirtualItems)
            throw new TurboException(TurboErrorCodeEnum.WiredFloorItemLimitReached);

        return await FurniModule.AddOffMapItemAsync(
            stackId,
            definition,
            ownerId,
            itemId,
            extraData,
            ct
        );
    }

    /// <summary>Takes a virtual item out of the room. False for an item that is not one.</summary>
    public async Task<bool> RemoveVirtualItemAsync(RoomObjectId itemId, CancellationToken ct)
    {
        if (!await FurniModule.RemoveOffMapItemAsync(itemId, ct))
            return false;

        ForgetFurniValues(itemId);

        return true;
    }
}
