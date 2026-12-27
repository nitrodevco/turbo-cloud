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
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>
/// "Move user to furni", the user equivalent of "Move furni to user" (Wired Faculty, variables-info
/// #8): moves each selected user onto one of the picked furni, chosen at random per user. Param 0
/// is what happens to a walk the user was on (<c>wiredfurni.params.user_move.walkmode.0</c> to
/// <c>.2</c>): they keep walking to where they were going if the move took them closer
/// (<see cref="RoomAvatarModule.IsCloserToGoal"/>), keep walking, or stop. One already on the
/// furni's tile, or stepping onto it, is not moved and walks on whatever the option.
/// </summary>
[RoomObjectLogic("wf_act_user_to_furni")]
public class WiredActionUserToFurni(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureWiredActionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredActionType.MOVE_USER_TO_FURNI;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [new WiredEnumParamRule<WiredUserWalkModeType>(WiredUserWalkModeType.KeepWalkingIfCloser)];

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() => [WiredSources.Furni];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() => [WiredSources.Users];

    public override async Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct)
    {
        var selection = ctx.GetSelection(this);
        var items = GetFloorItems(selection);
        var players = GetAvatars(selection);

        if (items.Count == 0 || players.Count == 0)
            return false;

        var mode = GetIntParamOrDefault(0, WiredUserWalkModeType.KeepWalkingIfCloser);
        var map = MapModule;
        var moved = false;

        foreach (var player in players)
        {
            var target = items[Random.Shared.Next(items.Count)];
            var tileIdx = map.ToIdx(target.X, target.Y);

            // A walking user is moved as a walk, going on after it or not; a standing one slides
            // (official client capture 2026-12-27, lab ctx71 x and ctx75 s, w).
            moved |= KeepsWalking(player, tileIdx, mode)
                ? await ctx.ProcessUserPushAsync(player, tileIdx)
                : await ctx.ProcessUserMovementAsync(
                    player,
                    tileIdx,
                    player.IsWalking ? SlideAvatarMoveType.Move : SlideAvatarMoveType.Slide
                );
        }

        return moved;
    }

    /// <summary>
    /// Whether a walk goes on after the move. One on its last step ends whatever the option
    /// (official client capture 2026-12-27, lab ctx76 last, 2/2).
    /// </summary>
    private bool KeepsWalking(IRoomAvatar avatar, int tileIdx, WiredUserWalkModeType mode) =>
        avatar.IsWalking
        && avatar.TilePath.Count > 0
        && avatar.GoalTileId != tileIdx
        && MapModule.TileOf(avatar) != tileIdx
        && (
            mode == WiredUserWalkModeType.KeepWalking
            || (
                mode == WiredUserWalkModeType.KeepWalkingIfCloser
                && AvatarModule.IsCloserToGoal(avatar, tileIdx)
            )
        );
}
