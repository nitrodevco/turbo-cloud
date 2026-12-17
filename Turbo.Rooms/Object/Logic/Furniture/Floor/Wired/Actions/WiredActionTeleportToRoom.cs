using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Snapshots;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>
/// Sends the selected users to another room. The client offers no room input, so the target
/// comes from a room linker (<c>wf_room_linker</c>) among the box's furni: it leads to wherever
/// its other half stands now. Of several, one is taken at random each time the box runs; furni
/// that are no room linker (a selector may bring any) are passed over. With no linker it sends
/// nobody: the box takes no text, so nothing else names a room.
/// </summary>
[RoomObjectLogic("wf_act_teleport_to_room")]
public class WiredActionTeleportToRoom(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredActionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredActionType.TELEPORT_TO_ROOM;

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() => [WiredSources.Furni];

    // Room linkers only, as Habbo's editor says when anything else is picked ("Can only select
    // wired room linkers!", wiredfurni.error.require_room_linker). A teleporter is not one: it
    // is stepped into, and its pair would let this box's users past that room's door.
    protected override string? RefusePickInSlot(int slot, IRoomItem? item) =>
        item?.Logic is FurnitureRoomLinkerLogic ? null : WiredSaveErrors.REQUIRE_ROOM_LINKER;

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() => [WiredSources.Users];

    public override async Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct)
    {
        var selection = ctx.GetSelection(this);
        var destination = await ResolveDestinationAsync(selection, ct);

        if (destination is not var (roomId, entry) || roomId == _roomGrain.RoomId)
            return false;

        var players = GetPlayers(selection);

        if (players.Count == 0)
            return false;

        // Told, not awaited: this runs in the room tick.
        foreach (var player in players)
            GrainFactory
                .ForwardPlayerToRoomAsync(player.PlayerId, roomId, entry, CancellationToken.None)
                .LogAndForget(
                    Logger,
                    "forward player {PlayerId} to room {RoomId}",
                    player.PlayerId,
                    roomId
                );

        return true;
    }

    /// <summary>
    /// Where one of the box's room linkers, taken at random, leads and how arriving there
    /// counts. A linker naming one fixed room is a room network; one naming its other half
    /// leads to that half, where the player arrives. Null when no linker is among them or the
    /// one taken leads nowhere.
    /// </summary>
    private async Task<(RoomId RoomId, RoomEntrySnapshot Entry)?> ResolveDestinationAsync(
        IWiredSelectionSet selection,
        CancellationToken ct
    )
    {
        var linkers = GetFloorItems(selection)
            .Where(x => x.Logic is FurnitureRoomLinkerLogic)
            .ToList();

        if (linkers.Count > 0)
        {
            var item = linkers[Random.Shared.Next(linkers.Count)];
            var linker = FurnitureExtraDataSections.Read<RoomLinkerData>(
                item.ExtraData,
                item.Definition.ExtraData,
                RoomLinkerData.SECTION,
                Logger
            );

            if (linker is { RoomId: > 0 })
                return (
                    RoomId.Parse(linker.RoomId),
                    new RoomEntrySnapshot
                    {
                        Method = RoomEntryMethodType.RoomNetwork,
                        TeleportId = 0,
                        SourceRoomId = _roomGrain.RoomId,
                    }
                );

            if (linker is { ItemId: > 0 })
            {
                var pairedRoomId = await FurniModule.GetRoomIdOfItemAsync(linker.ItemId, ct);

                if (pairedRoomId is not null)
                    return (
                        pairedRoomId.Value,
                        new RoomEntrySnapshot
                        {
                            Method = RoomEntryMethodType.Teleport,
                            TeleportId = linker.ItemId,
                            SourceRoomId = _roomGrain.RoomId,
                        }
                    );
            }
        }

        return null;
    }
}
