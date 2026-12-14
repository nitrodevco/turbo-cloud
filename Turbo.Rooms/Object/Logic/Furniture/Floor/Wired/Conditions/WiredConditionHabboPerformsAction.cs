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

/// <summary>True when the triggering avatars are in the state of the action in param 0.</summary>
[RoomObjectLogic("wf_cnd_user_performs_action")]
public class WiredConditionHabboPerformsAction(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredConditionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredConditionType.PERFORMING_ACTION;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [new WiredEnumParamRule<WiredAvatarActionType>(WiredAvatarActionType.Wave)];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() => [WiredSources.Users];

    // The sign ("17") or the dance ("dance 4") the editor narrows to, nothing otherwise
    // (habbo-js common/utils/WiredUserAction.js): "dance 4" is the longest it writes.
    protected override int GetStringParamMaxLength() => 7;

    // The users' quantifier radio (quantifierType 2 in the official Opens of codes 32 and 33,
    // 2026-10-20T17-37-19).
    protected override WiredQuantifierType QuantifierType => WiredQuantifierType.Users;

    protected override bool EvaluateCore(IWiredProcessingContext ctx)
    {
        var action = GetIntParamOrDefault(0, WiredAvatarActionType.Wave);
        var avatars = GetAvatars(ctx.GetSelection(this));

        return Quantify(
            avatars.Select(x =>
                WiredAvatarActionMatcher.IsPerforming(x, action, _wiredData.StringParam, NowMs())
            ),
            QuantifierRequiresAll
        );
    }
}
