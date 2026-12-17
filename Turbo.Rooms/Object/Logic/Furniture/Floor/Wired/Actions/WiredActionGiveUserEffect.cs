using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Snapshots.Wired.Variables;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>
/// "Give User Effect" (habbo-js 140 <c>UnknownDefaultActionType_84d688</c>): the wired effect of
/// the users (<c>@wired_effect</c>), one of the offered ones or the one of a picked effect furni;
/// 0 takes it off.
/// </summary>
[RoomObjectLogic("wf_act_give_user_effect")]
public class WiredActionGiveUserEffect(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredActionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredActionType.GIVE_USER_EFFECT;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [WiredRules.NonNegative(), new WiredBoolParamRule(false)];

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() => [WiredSources.Furni];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() => [WiredSources.Users];

    public override List<WiredVariableContextSnapshot> GetWiredContextSnapshots() =>
        [WiredUserEffects.Context(WiredConfig, _roomGrain._definitionProvider)];

    public override Task<bool> ApplyWiredUpdateAsync(
        ActionContext ctx,
        UpdateWiredMessage update,
        CancellationToken ct
    )
    {
        RefuseUserEffect(update);

        return base.ApplyWiredUpdateAsync(ctx, update, ct);
    }

    public override async Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct)
    {
        // Several effect furni: the first that names one (inference).
        if (GetUserEffects(ctx) is not [var effectId, ..])
            return false;

        var changed = false;

        foreach (var avatar in GetAvatars(ctx.GetSelection(this)))
            changed |= await AvatarModule.SetAvatarWiredEffectAsync(avatar.ObjectId, effectId, ct);

        return changed;
    }
}
