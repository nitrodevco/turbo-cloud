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

/// <summary>
/// "Remove from Group": the users leave the group; with the second param an invitation they have
/// not answered is taken back too.
/// </summary>
[RoomObjectLogic("wf_act_remove_group")]
public class WiredActionRemoveFromGroup(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredGroupActionLogic(stuffDataFactory, ctx)
{
    private const int PARAM_CANCEL_INVITATION = 1;

    public override int WiredCode => (int)WiredActionType.REMOVE_FROM_GROUP;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [WiredRules.NonNegative(), new WiredBoolParamRule(false) { NonZeroIsTrue = true }];

    // A save of the group alone was taken, the invitation left as it is (official client capture
    // 2026-12-23).
    protected override int GetRequiredIntParamCount() => 1;

    public override Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct)
    {
        if (_roomGrain._groupInvitations is not { } gateway || GroupId.Value <= 0)
            return Task.FromResult(false);

        var players = GetPlayers(ctx.GetSelection(this));

        foreach (var player in players)
            // Not waited for: the group tells the room when a member of it left.
            gateway
                .RemoveByWiredAsync(
                    GroupId,
                    player.PlayerId,
                    GetIntParamOrDefault(PARAM_CANCEL_INVITATION, false),
                    CancellationToken.None
                )
                .LogAndForget(
                    Logger,
                    "remove player {PlayerId} from group {GroupId} by wired of room {RoomId}",
                    player.PlayerId,
                    GroupId,
                    _roomGrain.RoomId
                );

        return Task.FromResult(players.Count > 0);
    }
}
