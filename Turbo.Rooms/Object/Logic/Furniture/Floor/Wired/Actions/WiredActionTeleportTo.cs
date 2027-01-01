using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>
/// Teleports the selected users onto one of the picked furni, chosen at random. The user gets the
/// teleport effect when the box fires, is set on the target later by a plain status update, never
/// a wired movement, and loses the effect after that (official client capture 2026-10-16,
/// walk-on + Teleport To, 2 of 2 runs each way). Param 0 is the editor's "fast teleportation":
/// without it effect 4, the user walks on, lands +2.0 s, effect off +3.5 s; with it effect 235,
/// the walk ends on the tile being stepped onto (standing at the next cycle), lands +1.0 s,
/// effect off +1.5 s. A furni nobody can stand on puts the user beside it (<see cref="TryGetLandingTile"/>).
/// </summary>
[RoomObjectLogic("wf_act_teleport_to")]
public class WiredActionTeleportTo(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureWiredActionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredActionType.TELEPORT;

    public override List<IWiredParamRule> GetIntParamRules() => [new WiredBoolParamRule(false)];

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() => [WiredSources.Furni];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() => [WiredSources.Users];

    public override async Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct)
    {
        var selection = ctx.GetSelection(this);
        var items = GetFloorItems(selection);
        var players = GetAvatars(selection);

        if (items.Count == 0 || players.Count == 0)
            return false;

        var fast = GetIntParamOrDefault(0, false);
        var moved = false;

        foreach (var player in players)
        {
            var target = items[Random.Shared.Next(items.Count)];

            if (!TryGetLandingTile(player, target, out var tileIdx))
                continue;

            moved |= await AvatarModule.TeleportAvatarAsync(player, tileIdx, fast, ct);
        }

        return moved;
    }

    /// <summary>
    /// Where the user lands for a furni: on its tile when it can be stood on, otherwise on the
    /// first free tile beside it, starting with the one in front of it (its rotation) and going
    /// round clockwise, diagonals included, whatever the height (official client capture
    /// 2026-10-18 onto an antenna: rotation 0, 2, 4, 6 landed north, east, south, west of it, 2/2
    /// each; the front tile taken, the next clockwise, 2/2 each for 6 -> 7, 6+7 -> 0, 0 -> 1).
    /// Users on a tile are no obstacle to a teleport; nowhere to stand means no teleport.
    /// </summary>
    private bool TryGetLandingTile(IRoomAvatar avatar, IRoomFloorItem furni, out int tileIdx)
    {
        tileIdx = MapModule.ToIdx(furni.X, furni.Y);

        if (!MapModule.InBounds(tileIdx))
            return false;

        if (MapModule.CanAvatarWalk(avatar, tileIdx, true, ignoreAvatars: true))
            return true;

        var front = furni.Rotation == Rotation.None ? 0 : (int)furni.Rotation;

        for (var turn = 0; turn < 8; turn++)
        {
            if (
                MapModule.TryGetTileInFront(
                    tileIdx,
                    (Rotation)((front + turn) % 8),
                    out var besideIdx
                ) && MapModule.CanAvatarWalk(avatar, besideIdx, true, ignoreAvatars: true)
            )
            {
                tileIdx = besideIdx;

                return true;
            }
        }

        return false;
    }
}
