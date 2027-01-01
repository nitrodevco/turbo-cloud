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
using Turbo.Primitives.Rooms.Snapshots.Wired.Variables;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;

/// <summary>
/// "User Has Effect" (habbo-js 140 <c>UnknownDefaultConditionType_e4c7cb</c>): the effect every
/// user shows is the chosen one, or one of the picked effect furni's. "None" is a user who shows
/// none.
/// </summary>
[RoomObjectLogic("wf_cnd_user_has_effect")]
public class WiredConditionUserHasEffect(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredConditionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredConditionType.USER_HAS_EFFECT;

    protected override WiredQuantifierType QuantifierType => WiredQuantifierType.Users;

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

    protected override bool EvaluateCore(IWiredProcessingContext ctx)
    {
        var effects = GetUserEffects(ctx);

        return Quantify(
            GetAvatars(ctx.GetSelection(this)).Select(x => effects.Contains(x.ShownEffectId)),
            QuantifierRequiresAll
        );
    }
}
