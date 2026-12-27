using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>
/// "User Walks to Furni": the users walk to one of the furni. It "only works while the user's
/// camera is controlled by Wired"; for anyone else it does nothing and the room's monitor says so.
/// </summary>
[RoomObjectLogic("wf_act_user_walk_to_furni")]
public class WiredActionUserWalkToFurni(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredActionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredActionType.USER_WALK_TO_FURNI;

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() => [WiredSources.Furni];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() => [WiredSources.Users];

    public override async Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct)
    {
        var selection = ctx.GetSelection(this);
        var items = GetFloorItems(selection);
        var done = false;

        foreach (var player in GetPlayers(selection))
        {
            if (!CinematicSystem.IsControlled(player.PlayerId))
            {
                WiredMonitorSystem.RecordError(WiredErrorKind.CameraNotControlled, NowMs());

                continue;
            }

            if (items.Count == 0)
                continue;

            var item = items[Random.Shared.Next(items.Count)];

            done |=
                BotModule.IsOnItem(player, item)
                || await BotModule.WalkTowardItemAsync(player, item, ct);
        }

        return done;
    }
}
