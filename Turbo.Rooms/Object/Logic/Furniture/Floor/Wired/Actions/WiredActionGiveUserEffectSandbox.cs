using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>
/// "Give User Effect (sandbox)": the wired effect of the users by its number, any the hotel has
/// and does not block (<see cref="Configuration.WiredConfig.BlockedSandboxEffectIds"/>); 0 takes
/// it off.
/// </summary>
[RoomObjectLogic("wf_act_give_user_effect_sandbox")]
public class WiredActionGiveUserEffectSandbox(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredActionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredActionType.GIVE_USER_EFFECT_SANDBOX;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [new WiredEffectParamRule(AvatarEffects, WiredEffectParamRule.NONE)];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() => [WiredSources.Users];

    public override Task<bool> ApplyWiredUpdateAsync(
        ActionContext ctx,
        UpdateWiredMessage update,
        CancellationToken ct
    )
    {
        if (update.IntParams is not [var effectId] || !IsAllowed(effectId))
            throw new WiredSaveRefusedException(WiredSaveErrors.USER_EFFECT_INVALID_SANDBOX_EFFECT);

        return base.ApplyWiredUpdateAsync(ctx, update, ct);
    }

    public override async Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct)
    {
        var effectId = GetIntParamOrDefault(0, WiredEffectParamRule.NONE);

        // The hotel may have blocked it, or lost it, since the box was saved.
        if (!IsAllowed(effectId))
            return false;

        var changed = false;

        foreach (var avatar in GetAvatars(ctx.GetSelection(this)))
            changed |= await AvatarModule.SetAvatarWiredEffectAsync(avatar.ObjectId, effectId, ct);

        return changed;
    }

    private bool IsAllowed(int effectId) =>
        (effectId == WiredEffectParamRule.NONE || AvatarEffects.Has(effectId))
        && !WiredConfig.BlockedSandboxEffectIds.Contains(effectId);
}
