using System;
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
/// the users (<c>@wired_effect</c>), one of the offered ones or the one of an effect furni; 0
/// takes it off.
/// </summary>
[RoomObjectLogic("wf_act_give_user_effect")]
public class WiredActionGiveUserEffect(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredActionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredActionType.GIVE_USER_EFFECT;

    public override List<IWiredParamRule> GetIntParamRules() => UserEffectRules;

    protected override int GetRequiredIntParamCount() => 0;

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() => [WiredSources.Furni];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() => [WiredSources.Users];

    public override List<WiredVariableContextSnapshot> GetWiredContextSnapshots() =>
        [WiredUserEffects.Context(WiredConfig)];

    public override Task<bool> ApplyWiredUpdateAsync(
        ActionContext ctx,
        UpdateWiredMessage update,
        CancellationToken ct
    )
    {
        RefuseUserEffect(update);

        return base.ApplyWiredUpdateAsync(ctx, update, ct);
    }

    public override Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct)
    {
        var effects = GetUserEffects(ctx);
        var avatars = GetAvatars(ctx.GetSelection(this));

        if (effects.Count == 0 || avatars.Count == 0)
            return Task.FromResult(false);

        // Of several effect furni each user gets one drawn anew every firing (official client
        // capture 2026-12-23).
        GiveWiredEffect(avatars, () => effects[Random.Shared.Next(effects.Count)]);

        return Task.FromResult(true);
    }
}
