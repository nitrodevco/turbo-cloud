using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>"Invite to Group": the users are sent an invitation to the group, as from wired.</summary>
[RoomObjectLogic("wf_act_invite_group")]
public class WiredActionInviteToGroup(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureWiredGroupActionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredActionType.INVITE_TO_GROUP;

    public override List<IWiredParamRule> GetIntParamRules() => [WiredRules.NonNegative()];

    public override Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct)
    {
        if (_roomGrain._groupInvitations is not { } gateway || GroupId.Value <= 0)
            return Task.FromResult(false);

        var invited = false;

        foreach (var player in GetPlayers(ctx.GetSelection(this)))
        {
            // A member is passed over and not counted: thirteen in a minute raised no limit
            // (official client capture 2026-12-23).
            if (player.GuildMemberships.Contains(GroupId))
                continue;

            if (!WiredSystem.TryTakeGroupInvitation(player.PlayerId))
                continue;

            // Not waited for: the group's own work is no reason to hold up the room.
            gateway
                .InviteByWiredAsync(
                    GroupId,
                    player.PlayerId,
                    _roomGrain.RoomId,
                    CancellationToken.None
                )
                .LogAndForget(
                    Logger,
                    "invite player {PlayerId} to group {GroupId} from room {RoomId}",
                    player.PlayerId,
                    GroupId,
                    _roomGrain.RoomId
                );
            invited = true;
        }

        return Task.FromResult(invited);
    }
}
