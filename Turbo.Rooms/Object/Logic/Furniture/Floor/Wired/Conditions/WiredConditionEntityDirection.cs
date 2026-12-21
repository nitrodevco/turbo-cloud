using System.Collections.Generic;
using System.Linq;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;

/// <summary>True when the triggering users face one of the directions in the param 0 bitmask.</summary>
[RoomObjectLogic("wf_cnd_actor_dir")]
public class WiredConditionEntityDirection(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredConditionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredConditionType.USER_DIRECTION;

    // Eight checkboxes; Habbo stored 256 and 511 as 255, and 0 never held (official client capture
    // 2026-12-21, qlab-ctx29 r2). Inference: a number below 0, not tried, is pulled up the same way.
    public override List<IWiredParamRule> GetIntParamRules() =>
        [new WiredClampParamRule(0, 255, 0)];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() => [WiredSources.Users];

    // The users' quantifier radio (quantifierType 2 in the official Open of code 37, 2026-10-20T17-37-19).
    protected override WiredQuantifierType QuantifierType => WiredQuantifierType.Users;

    protected override bool EvaluateCore(IWiredProcessingContext ctx)
    {
        var mask = GetIntParamOrDefault(0, 0);

        if (mask == 0)
            return false;

        var players = GetAvatars(ctx.GetSelection(this));

        return Quantify(
            players.Select(p => (mask & (1 << (int)p.Rotation)) != 0),
            QuantifierRequiresAll
        );
    }
}
